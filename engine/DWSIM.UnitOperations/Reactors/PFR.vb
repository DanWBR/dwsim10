'    PFR Calculation Routines 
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


Imports DWSIM.Thermodynamics.BaseClasses
Imports System.Math
Imports System.Linq
Imports DWSIM.Interfaces.Enums
Imports DWSIM.SharedClasses
Imports DWSIM.Thermodynamics.Streams
Imports DWSIM.Thermodynamics
Imports DWSIM.ExtensionMethods
Imports OxyPlot
Imports OxyPlot.Axes
Imports DWSIM.UnitOperations.Streams
Imports System.Xml.Serialization
Imports DotNumerics.Optimization
Imports Microsoft.Research.Oslo
Imports DWSIM.Localization

Namespace Reactors

    ''' <summary>
    ''' Represents a single compound's flow and composition data at one point along the PFR length,
    ''' used to build the reactor profile.
    ''' </summary>
    <System.Serializable()> Public Class ProfileItem

        ''' <summary>Gets or sets the compound name.</summary>
        Public Property Compound As String = ""
        ''' <summary>Gets or sets the compound mass flow rate (kg/s).</summary>
        Public Property MassFlow As Double = 0.0
        ''' <summary>Gets or sets the compound molar flow rate (mol/s).</summary>
        Public Property MolarFlow As Double = 0.0
        ''' <summary>Gets or sets the compound mass fraction.</summary>
        Public Property MassFraction As Double = 0.0
        ''' <summary>Gets or sets the compound molar fraction.</summary>
        Public Property MolarFraction As Double = 0.0
        ''' <summary>Gets or sets the compound molar concentration (mol/mï¿½).</summary>
        Public Property MolarConcentration As Double = 0.0
        ''' <summary>Gets or sets the compound mass concentration (kg/mï¿½).</summary>
        Public Property MassConcentration As Double = 0.0

    End Class

    ''' <summary>
    ''' Represents a Plug Flow Reactor (PFR) that integrates kinetic, heterogeneous catalytic, and
    ''' conversion reactions along the reactor length using an ODE solver. Temperature, pressure,
    ''' and composition profiles are computed section by section.
    ''' </summary>
    <System.Serializable()> Public Partial Class Reactor_PFR

        Inherits Reactor

        ''' <summary>Defines the sizing calculation mode for the PFR.</summary>
        Public Enum SizingType
            ''' <summary>Reactor length is specified; diameter is calculated from volume.</summary>
            Length = 0
            ''' <summary>Reactor diameter is specified; length is calculated from volume.</summary>
            Diameter = 1
        End Enum

        ''' <summary>Gets the list of equipment sub-types available for this reactor.</summary>
        Public Overrides ReadOnly Property EquipmentTypes As List(Of String)
            Get
                Return New List(Of String) From {"", "Tubular", "Fixed Bed", "Fluidized Bed"}
            End Get
        End Property

        ''' <summary>Creates the dimensions list (Volume, Length, Diameter) for this PFR.</summary>
        Public Overrides Sub CreateDimensionsList()

            Dimensions = New List(Of IDimension)
            Dimensions.Add(New Dimension With {.Name = DimensionName.Volume, .IsUserDefined = False})
            Dimensions.Add(New Dimension With {.Name = DimensionName.Length, .IsUserDefined = False})
            Dimensions.Add(New Dimension With {.Name = DimensionName.Diameter, .IsUserDefined = False})

        End Sub

        ''' <summary>Updates the dimension values from the current reactor geometry.</summary>
        Public Overrides Sub UpdateDimensionsList()

            Dimensions(0).Value = Volume
            Dimensions(1).Value = Length
            Dimensions(2).Value = Diameter

        End Sub

        ''' <summary>Gets or sets the sizing calculation mode for the PFR.</summary>
        Public Property ReactorSizingType As SizingType = SizingType.Length

        Private _IObj As InspectorItem

        Dim C0 As Dictionary(Of String, Double)
        Dim C As Dictionary(Of String, Double)

        Dim Ri As Dictionary(Of String, Double)

        Dim Kf, Kr As ArrayList

        Dim N00 As Dictionary(Of String, Double)

        ''' <summary>
        ''' Rate of each reaction at the current integration point, keyed by reaction ID, converted to SI units
        ''' from the reaction's rate unit.
        ''' </summary>
        Public Rxi As New Dictionary(Of String, Double)
        ''' <summary>
        ''' Extent of each reaction over the whole reactor, keyed by reaction ID. Computed after the solve from the
        ''' change in the base reactant molar flow between feed and outlet, divided by its stoichiometric coefficient,
        ''' and split among reactions that share the base reactant in proportion to their rates. Stored in mol/s,
        ''' the SI molar flow unit, like the CSTR.
        ''' </summary>
        Public RxiT As New Dictionary(Of String, Double)
        ''' <summary>
        ''' Heat of each reaction over the whole reactor, keyed by reaction ID: the reaction heat (kJ/kmol of base compound)
        ''' times the base compound consumed (the extent in <see cref="RxiT"/> times its stoichiometric coefficient, mol/s)
        ''' divided by 1000, a heat flow in kW.
        ''' </summary>
        Public DHRi As New Dictionary(Of String, Double)
        ''' <summary>Heat of reaction released in each integration segment along the reactor, in kW, one entry per segment.</summary>
        Public DHRT As New List(Of Double)

        ''' <summary>
        ''' Profile data points along the reactor, used by the profile charts. Each entry is a Double array with the
        ''' axial position (m), the molar concentration of each compound (mol/m3), the temperature (K) and the pressure (Pa).
        ''' </summary>
        Public points As ArrayList

        ''' <summary>Gets or sets the composition/flow/temperature profile computed along the reactor length.</summary>
        Public Property Profile As List(Of Tuple(Of Double, Double, Double, List(Of ProfileItem)))

        Dim activeAL As Integer = 0

        <System.NonSerialized()> Dim ims As MaterialStream

        ''' <summary>Gets a value indicating whether this reactor supports dynamic simulation mode.</summary>
        Public Overrides ReadOnly Property SupportsDynamicMode As Boolean = True

        ''' <summary>Gets a value indicating whether this reactor exposes dedicated dynamic-mode properties.</summary>
        Public Overrides ReadOnly Property HasPropertiesForDynamicMode As Boolean = True


        ''' <summary>The classic (WinForms) editor window open for this reactor, if any. Not saved with the flowsheet.</summary>
        <NonSerialized> <Xml.Serialization.XmlIgnore> Public f As Object

        Private VolumeFraction As Double = 1.0

        ''' <summary>Gets or sets the number of parallel tubes in the reactor.</summary>
        Public Property NumberOfTubes As Integer = 1

        ''' <summary>Gets or sets the reactor tube length (m).</summary>
        Public Property Length As Double = 1.0

        ''' <summary>Gets or sets the reactor tube internal diameter (m).</summary>
        Public Property Diameter As Double = 0.1

        ''' <summary>Gets or sets the total reactor volume (mï¿½).</summary>
        Public Property Volume As Double = 1.0

        ''' <summary>Gets or sets the volume increment (mï¿½) used as the ODE integration step.</summary>
        Public Property dV As Double = 0.01

        Private Property currentdV As Double

        ''' <summary>Gets or sets the catalyst mass loading (kg/mï¿½ of reactor volume).</summary>
        Public Property CatalystLoading As Double = 0.0#

        ''' <summary>Gets or sets the void fraction of the catalyst bed (0ï¿½1).</summary>
        Public Property CatalystVoidFraction As Double = 0.0#

        ''' <summary>Gets or sets the catalyst particle equivalent diameter (m).</summary>
        Public Property CatalystParticleDiameter As Double = 0.0#

        ''' <summary>Gets or sets the catalyst particle sphericity (0-1).</summary>
        Public Property CatalystParticleSphericity As Double = 1.0#

        ''' <summary>Gets or sets the calculated residence time (s).</summary>
        Public Property ResidenceTime As Double = 0.0#

        ''' <summary>Gets or sets whether a user-defined total pressure drop is used instead of computing it from the Ergun equation.</summary>
        Public Property UseUserDefinedPressureDrop As Boolean = False

        ''' <summary>Gets or sets the user-defined total pressure drop (Pa) when <see cref="UseUserDefinedPressureDrop"/> is <c>True</c>.</summary>
        Public Property UserDefinedPressureDrop As Double = 0.0

        ''' <summary>Gets or sets the slurry viscosity model index (0 = default).</summary>
        Public Property SlurryViscosityMode As Integer = 0

        ''' <summary>Gets or sets the internal ODE solver type index (0 = Oslo/RK, 1 = manual Euler).</summary>
        Public Property InternalSolver As Integer = 0

        ''' <summary>Initializes a new default instance of the <see cref="Reactor_PFR"/> class.</summary>
        Public Sub New()

            MyBase.New()

        End Sub

        ''' <summary>
        ''' Initializes a new instance of the <see cref="Reactor_PFR"/> class with a name and description.
        ''' </summary>
        ''' <param name="name">The display name of the PFR.</param>
        ''' <param name="description">A brief description of the PFR.</param>
        Public Sub New(ByVal name As String, ByVal description As String)

            MyBase.New()
            Me.ComponentName = name
            Me.ComponentDescription = description

            N00 = New Dictionary(Of String, Double)
            C0 = New Dictionary(Of String, Double)
            C = New Dictionary(Of String, Double)
            Ri = New Dictionary(Of String, Double)
            DHRi = New Dictionary(Of String, Double)
            Kf = New ArrayList
            Kr = New ArrayList
            Rxi = New Dictionary(Of String, Double)

        End Sub

        ''' <summary>Creates a deep copy of this reactor via XML serialization.</summary>
        Public Overrides Function CloneXML() As Object
            Dim obj As ICustomXMLSerialization = New Reactor_PFR()
            obj.LoadData(Me.SaveData)
            Return obj
        End Function

        ''' <summary>Restores the reactor state, including accumulation streams and profile data, from XML.</summary>
        Public Overrides Function LoadData(data As List(Of XElement)) As Boolean

            AccumulationStreams = New List(Of MaterialStream)
            Dim ael = (From xel As XElement In data Select xel Where xel.Name = "AccumulationStreams").FirstOrDefault
            If Not ael Is Nothing Then
                For Each xel In ael.Elements
                    Dim as1 As New MaterialStream()
                    as1.LoadData(xel.Elements.ToList)
                    BindLoadedContents(as1)
                    AccumulationStreams.Add(as1)
                Next
            End If
            Return MyBase.LoadData(data)

        End Function

        ''' <summary>Serializes the reactor state, including profile and accumulation streams, to XML.</summary>
        Public Overrides Function SaveData() As List(Of XElement)

            Dim elements As List(Of XElement) = MyBase.SaveData()

            If AccumulationStreams IsNot Nothing Then
                Dim astr As New XElement("AccumulationStreams")
                elements.Add(astr)
                For Each mstream In AccumulationStreams
                    astr.Add(New XElement("AccumulationStream", mstream.SaveData()))
                Next
            End If

            Return elements

        End Function

        ''' <summary>
        ''' Returns the volumetric flow of the phase the reaction takes place in.
        ''' </summary>
        ''' <remarks>
        ''' A single supercritical phase can be reported as a liquid by one property package and as a
        ''' vapour by another, while the reaction phase names only one of the two; when the phase named
        ''' by the reaction is empty and the stream carries a single phase, that phase is the reaction
        ''' volume whatever it is called.
        ''' </remarks>
        Private Function GetReactionPhaseVolumetricFlow(rxphase As ReactionPhase) As Double

            Dim Qf As Double

            Select Case rxphase
                Case ReactionPhase.Vapor
                    Qf = ims.Phases(2).Properties.volumetric_flow.GetValueOrDefault()
                Case ReactionPhase.Liquid
                    Qf = ims.Phases(1).Properties.volumetric_flow.GetValueOrDefault()
                Case ReactionPhase.Mixture
                    Qf = ims.Phases(0).Properties.volumetric_flow.GetValueOrDefault()
                Case ReactionPhase.Vapor_Solid
                    Qf = ims.Phases(2).Properties.volumetric_flow.GetValueOrDefault() +
                        ims.Phases(7).Properties.volumetric_flow.GetValueOrDefault()
                Case ReactionPhase.Liquid_Solid
                    Qf = ims.Phases(1).Properties.volumetric_flow.GetValueOrDefault() +
                        ims.Phases(7).Properties.volumetric_flow.GetValueOrDefault()
            End Select

            If Qf > 0.0 Then Return Qf

            ' the whole stream sits in one phase, and it is not the one the reaction names
            For Each phaseid In New Integer() {2, 3, 4, 5, 6, 7}
                If ims.Phases(phaseid).Properties.molarfraction.GetValueOrDefault > 0.9999999 Then
                    Return ims.Phases(0).Properties.volumetric_flow.GetValueOrDefault()
                End If
            Next

            Return 0.0

        End Function

        ''' <summary>
        ''' Evaluates the system of ODEs (molar flow derivatives with respect to volume) for the
        ''' PFR integration at the current position and composition.
        ''' </summary>
        ''' <param name="x">Current volume coordinate (mï¿½).</param>
        ''' <param name="y">Current molar flows (mol/s) for each compound.</param>
        ''' <returns>An array of derivatives dN/dV for each compound.</returns>
        Public Function ODEFunc(ByVal x As Double, ByVal y As Double()) As Double()

            _IObj?.SetCurrent

            Dim IObj2 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj2, "", "ODEFunc", "ODE solver for reactor concentrations", "", True)

            IObj2?.SetCurrent

            IObj2?.Paragraphs.Add("<h2>Input Vars</h2>")

            IObj2?.Paragraphs.Add(String.Format("Volume Step: {0}", x))
            IObj2?.Paragraphs.Add(String.Format("Compound Mole Flows: {0} mol/s", y.ToMathArrayString))

            IObj2?.Paragraphs.Add("<h2>Intermediate Calcs</h2>")

            Dim conv As New SystemsOfUnits.Converter

            Dim i As Integer
            Dim j As Integer
            Dim scBC As Double
            Dim BC As String

            Dim Qf As Double

            If Me.Reactions.Count > 0 Then

                Dim rxphase = FlowSheet.Reactions(Me.Reactions(0)).ReactionPhase

                Qf = GetReactionPhaseVolumetricFlow(rxphase)

                ' dividing by this below turns every concentration into infinity and every rate into
                ' NaN, which used to surface as a bare "the solver found no solution"
                If Qf <= 0.0 Then
                    Throw New Exception(String.Format(
                        "The reactions are set to take place in the {0} phase, and the stream doesn't have a {0} phase " &
                        "at {1:N2} K and {2:N0} Pa (phase molar fractions: vapour {3:N4}, liquid {4:N4}, solid {5:N4}). " &
                        "Check the reaction phase and the phase mapping of the property package.",
                        rxphase.ToString().Replace("_", " + "),
                        ims.Phases(0).Properties.temperature.GetValueOrDefault,
                        ims.Phases(0).Properties.pressure.GetValueOrDefault,
                        ims.Phases(2).Properties.molarfraction.GetValueOrDefault,
                        ims.Phases(1).Properties.molarfraction.GetValueOrDefault,
                        ims.Phases(7).Properties.molarfraction.GetValueOrDefault))
                End If

            End If

            For Each s As String In C0.Keys
                If y(j) < 0.0 Then
                    C(s) = 0.0
                Else
                    C(s) = y(j) / Qf
                End If
                j = j + 1
            Next

            IObj2?.Paragraphs.Add(String.Format("Compound Concentrations: {0} mol/m3", C.Values.ToArray.ToMathArrayString))

            'conversion factors for different basis other than molar concentrations
            Dim convfactors As Dictionary(Of String, Double)

            'loop through reactions
            Dim rxn As Reaction
            Dim ar = Me.ReactionsSequence(activeAL)

            i = 0
            Do
                'process reaction i
                rxn = FlowSheet.Reactions(ar(i))
                For Each sb As ReactionStoichBase In rxn.Components.Values
                    Ri(sb.CompName) = 0.0
                Next
                i += 1
            Loop Until i = ar.Count

            i = 0
            Do

                'process reaction i
                rxn = FlowSheet.Reactions(ar(i))
                BC = rxn.BaseReactant
                scBC = rxn.Components(BC).StoichCoeff

                IObj2?.Paragraphs.Add(String.Format("Reaction ID: {0}", rxn.Name))

                Dim T As Double = ims.Phases(0).Properties.temperature.GetValueOrDefault
                Dim P As Double = ims.Phases(0).Properties.pressure.GetValueOrDefault

                IObj2?.Paragraphs.Add(String.Format("T: {0} K", T))

                Dim rx As Double

                convfactors = Me.GetConvFactors(rxn, ims)

                Dim cvar As Double

                If rxn.ReactionKinetics = ReactionKinetics.Expression Then

                    If rxn.ReactionType = ReactionType.Kinetic Then

                        'calculate reaction constants

                        Dim kxf, kxr As Double

                        If rxn.ReactionKinFwdType = ReactionKineticType.Arrhenius Then

                            kxf = rxn.A_Forward * Exp(-SystemsOfUnits.Converter.Convert(rxn.E_Forward_Unit, "J/mol", rxn.E_Forward) / (8.314 * T))

                        Else

                            SetExpressionVariable(GetExpressionContext(rxn.ID), "T",
                                                  ims.Phases(0).Properties.temperature.GetValueOrDefault)

                            kxf = GetCompiledExpression(rxn.ID, rxn.ReactionKinFwdExpression).Evaluate

                        End If

                        If rxn.ReactionKinRevType = ReactionKineticType.Arrhenius Then

                            kxr = rxn.A_Reverse * Exp(-SystemsOfUnits.Converter.Convert(rxn.E_Reverse_Unit, "J/mol", rxn.E_Reverse) / (8.314 * T))

                        Else

                            SetExpressionVariable(GetExpressionContext(rxn.ID), "T",
                                                  ims.Phases(0).Properties.temperature.GetValueOrDefault)

                            kxr = GetCompiledExpression(rxn.ID, rxn.ReactionKinRevExpression).Evaluate

                        End If

                        If T < rxn.Tmin Or T > rxn.Tmax Then
                            kxf = 0.0#
                            kxr = 0.0#
                        End If

                        Dim rxf As Double = 1.0#
                        Dim rxr As Double = 1.0#

                        'kinetic expression

                        For Each sb As ReactionStoichBase In rxn.Components.Values
                            cvar = C(sb.CompName) * convfactors(sb.CompName)
                            If C(sb.CompName) <= 0.0 Then
                                rxf *= 0.0
                                rxr *= 0.0
                            Else
                                rxf *= cvar ^ sb.DirectOrder
                                rxr *= cvar ^ sb.ReverseOrder
                            End If
                        Next

                        rx = kxf * rxf - kxr * rxr

                        IObj2?.Paragraphs.Add(String.Format("Reaction Rate: {0} {1}", rx, rxn.VelUnit))

                        Rxi(rxn.ID) = SystemsOfUnits.Converter.ConvertToSI(rxn.VelUnit, rx)

                        Kf(i) = kxf
                        Kr(i) = kxr

                    ElseIf rxn.ReactionType = ReactionType.Heterogeneous_Catalytic Then

                        If T < rxn.Tmin Or T > rxn.Tmax Then

                            rx = 0.0

                        Else

                            Dim numval, denmval As Double

                            Dim context = GetExpressionContext(rxn.ID)

                            SetExpressionVariable(context, "T", T)

                            Dim ir As Integer = 1
                            Dim ip As Integer = 1
                            Dim ine As Integer = 1

                            For Each sb As ReactionStoichBase In rxn.Components.Values
                                cvar = C(sb.CompName) * convfactors(sb.CompName)
                                If sb.StoichCoeff < 0 Then
                                    IObj2?.Paragraphs.Add(String.Format("R{0} ({1}): {2} {3}", ir.ToString, sb.CompName, cvar, rxn.ConcUnit))
                                    SetExpressionVariable(context, "R" & ir.ToString, cvar)
                                    ir += 1
                                ElseIf sb.StoichCoeff > 0 Then
                                    IObj2?.Paragraphs.Add(String.Format("P{0} ({1}): {2} {3}", ip.ToString, sb.CompName, cvar, rxn.ConcUnit))
                                    SetExpressionVariable(context, "P" & ip.ToString, cvar)
                                    ip += 1
                                Else
                                    IObj2?.Paragraphs.Add(String.Format("N{0} ({1}): {2} {3}", ine.ToString, sb.CompName, cvar, rxn.ConcUnit))
                                    SetExpressionVariable(context, "N" & ine.ToString, cvar)
                                    ine += 1
                                End If
                            Next

                            numval = GetCompiledExpression(rxn.ID, rxn.RateEquationNumerator).Evaluate

                            denmval = GetCompiledExpression(rxn.ID, rxn.RateEquationDenominator).Evaluate

                            IObj2?.Paragraphs.Add(String.Format("Numerator Expression: {0}", rxn.RateEquationNumerator))
                            IObj2?.Paragraphs.Add(String.Format("Numerator Value: {0}", numval))
                            IObj2?.Paragraphs.Add(String.Format("Denominator Expression: {0}", rxn.RateEquationDenominator))
                            IObj2?.Paragraphs.Add(String.Format("Denominator Value: {0}", denmval))

                            rx = numval / denmval

                        End If

                        IObj2?.Paragraphs.Add(String.Format("Reaction Rate: {0} {1}", rx, rxn.VelUnit))

                        Rxi(rxn.ID) = SystemsOfUnits.Converter.ConvertToSI(rxn.VelUnit, rx)

                    End If

                Else

                    ' python script
                    Dim ir As Integer = 1
                    Dim ip As Integer = 1
                    Dim ine As Integer = 1

                    Dim vars As New Dictionary(Of String, Double)
                    Dim amounts As New Dictionary(Of String, Double)

                    For Each sb As ReactionStoichBase In rxn.Components.Values
                        If sb.StoichCoeff < 0 Then
                            vars.Add("R" & ir.ToString, C(sb.CompName) * convfactors(sb.CompName))
                            ir += 1
                        ElseIf sb.StoichCoeff > 0 Then
                            vars.Add("P" & ip.ToString, C(sb.CompName) * convfactors(sb.CompName))
                            ip += 1
                        ElseIf sb.StoichCoeff = 0 Then
                            vars.Add("N" & ine.ToString, C(sb.CompName) * convfactors(sb.CompName))
                            ine += 1
                        End If
                        amounts.Add(sb.CompName, C(sb.CompName) * convfactors(sb.CompName))
                    Next

                    Dim r = ProcessAdvancedKineticReactionRate(rxn.ScriptTitle, Me, rxn, T, P, vars, amounts)

                    'calculate reaction rate & convert to internal SI units
                    rx = SystemsOfUnits.Converter.ConvertToSI(rxn.VelUnit, r)

                    Rxi(rxn.ID) = rx

                End If

                For Each sb As ReactionStoichBase In rxn.Components.Values

                    If rxn.ReactionType = ReactionType.Kinetic Then
                        Ri(sb.CompName) += Rxi(rxn.ID) * sb.StoichCoeff / rxn.Components(BC).StoichCoeff
                    ElseIf rxn.ReactionType = ReactionType.Heterogeneous_Catalytic Then
                        Ri(sb.CompName) += Rxi(rxn.ID) * sb.StoichCoeff / rxn.Components(BC).StoichCoeff * Me.CatalystLoading / CatalystVoidFraction
                    End If

                Next

                i += 1

            Loop Until i = ar.Count

            Dim dy(Ri.Count - 1) As Double

            j = 0
            For Each kv As KeyValuePair(Of String, Double) In Ri
                dy(j) = -kv.Value
                j += 1
            Next

            IObj2?.Paragraphs.Add("<h2>Results</h2>")

            IObj2?.Paragraphs.Add(String.Format("Compound Mole Flow Variation: {0} mol/[m3.s]", dy.ToMathArrayString))

            IObj2?.Close()

            If Double.IsNaN(dy.Sum) Then Throw New Exception(L10n.T("PFR ODE solver failed to find a solution."))

            FlowSheet.CheckStatus()

            Return dy

        End Function

        ''' <summary>Registers the dynamic properties for dynamic simulation mode.</summary>
        Public Overrides Sub CreateDynamicProperties()

            AddDynamicProperty("Max Sections", L10n.T("Maximum number of sections to divide the PFR length in during dynamic calculations."), 20, UnitOfMeasure.none, 1.GetType())
            AddDynamicProperty("Reset Contents", L10n.T("Discards the section contents at the next run step and builds them again from the inlet stream, as on a first run."), False, UnitOfMeasure.none, True.GetType())

        End Sub

        ''' <summary>Gets or sets the list of accumulation streams used for dynamic-mode mass balance tracking.</summary>
        Public Property AccumulationStreams As New List(Of MaterialStream)

        <Xml.Serialization.XmlIgnore> Private TransportCarry As Double = 0.0

        ''' <summary>Passes the contents of one section through that section's volume (reaction and heat input).</summary>
        Private Sub PassThroughSection(sec As MaterialStream, nsec As Integer, es As EnergyStream)

            sec.SetFlowsheet(FlowSheet)
            sec.SetPropertyPackage(PropertyPackage)

            Dim W = sec.GetMassFlow()

            If W <= 0.0 Then
                sec.SetMassFlow(0.0)
                Return
            End If

            'the non-adiabatic mode adds the energy stream inside the section integration;
            'the adiabatic mode takes it here, spread over the sections
            If ReactorOperationMode = OperationMode.Adiabatic AndAlso es IsNot Nothing Then
                Dim Q = es.EnergyFlow.GetValueOrDefault()
                If Q <> 0.0 Then
                    sec.SetMassEnthalpy(sec.GetMassEnthalpy() + Q / nsec / W)
                    sec.SpecType = StreamSpec.Pressure_and_Enthalpy
                    sec.PropertyPackage.CurrentMaterialStream = sec
                    sec.Calculate(True, True)
                End If
            End If

            Calculate(sec)

            If sec.GetMassFlow() <= 0.0 Then sec.SetMassFlow(0.0)

        End Sub

        ''' <summary>Executes one dynamic simulation time step for the PFR.</summary>
        Public Overrides Sub RunDynamicModel()

            Select Case Me.ReactorOperationMode

                Case OperationMode.OutletTemperature, OperationMode.Isothermic

                    Throw New Exception(L10n.T("This calculation mode is not supported while in Dynamic Mode."))

            End Select

            Dim integratorID = FlowSheet.DynamicsManager.ScheduleList(FlowSheet.DynamicsManager.CurrentSchedule).CurrentIntegrator

            Dim integrator = FlowSheet.DynamicsManager.IntegratorList(integratorID)

            Dim timestep = integrator.IntegrationStep.TotalSeconds

            If integrator.RealTime Then timestep = Convert.ToDouble(integrator.RealTimeStepMs) / 1000.0

            Dim ims1 As MaterialStream = GetInletMaterialStream(0)

            Dim oms1 As MaterialStream = GetOutletMaterialStream(0)

            Dim es As EnergyStream = GetInletEnergyStream(1)

            Dim voidFactor As Double = 1.0
            If CatalystLoading > 0.0 AndAlso CatalystVoidFraction > 0.0 Then
                voidFactor = CatalystVoidFraction
            End If
            ResidenceTime = Volume * voidFactor / ims1.GetVolumetricFlow()

            If ResidenceTime < timestep Then

                Throw New Exception(L10n.T("The residence time of the fluid in the PFR is lower than the current Integrator Step. Please correct this issue and try again."))

            End If

            Dim MaxSections As Integer = CInt(GetDynamicProperty("Max Sections"))

            'the section count is fixed when the contents are built; the flow sets how fast they move.
            'a parcel advances one section every ResidenceTime / N seconds and passes through each
            'section (reaction and heat) once, so the outlet lags the inlet by the residence time
            'and contents at rest reproduce the steady-state reactor.

            Dim Reset As Boolean = GetDynamicProperty("Reset Contents")

            If Reset OrElse AccumulationStreams.Count = 0 OrElse AccumulationStreams.Count > MaxSections Then

                Dim NumberOfSections As Integer = CInt(Math.Max(1.0, Math.Min(Math.Floor(ResidenceTime / timestep), CDbl(MaxSections))))

                If AccumulationStreams.Count > 0 Then FlowSheet.ShowMessage(L10n.T("{0}: Resetting contents...", GraphicObject.Tag), IFlowsheet.MessageType.Warning)

                AccumulationStreams = New List(Of MaterialStream)
                SetDynamicProperty("Reset Contents", 0)
                TransportCarry = 0.0

                'the section integration reads the section volume from the list size, so fill it first
                For i As Integer = 0 To NumberOfSections - 1
                    AccumulationStreams.Add(ims1.CloneXML)
                Next
                For i As Integer = 0 To NumberOfSections - 1
                    If i > 0 Then AccumulationStreams(i) = AccumulationStreams(i - 1).CloneXML
                    PassThroughSection(AccumulationStreams(i), NumberOfSections, es)
                Next

            Else

                Dim nsec = AccumulationStreams.Count

                For Each astr In AccumulationStreams
                    astr.SetFlowsheet(FlowSheet)
                    astr.SetPropertyPackage(PropertyPackage)
                Next

                TransportCarry += timestep * nsec / ResidenceTime

                Dim whole = Math.Floor(TransportCarry + 0.000000001)
                TransportCarry = Math.Max(0.0, TransportCarry - whole)

                For k As Integer = 1 To CInt(Math.Min(whole, CDbl(nsec)))
                    AccumulationStreams.RemoveAt(nsec - 1)
                    AccumulationStreams.Insert(0, ims1.CloneXML)
                    For Each astr In AccumulationStreams
                        PassThroughSection(astr, nsec, es)
                    Next
                Next

            End If

            oms1.AssignFromPhase(PhaseLabel.Mixture, AccumulationStreams.Last, False)

            AccumulationStream = Nothing

            'the profile and the conversions read the concentrations of the last section integration,
            'which a step with no shift after loading a file has not run yet
            If C Is Nothing OrElse N00 Is Nothing Then Exit Sub

            'update profile

            points = New ArrayList

            Dim j As Integer = 1

            'Volume = PI * Diameter ^ 2 / 4 * Length
            If ReactorSizingType = SizingType.Length Then
                Diameter = (4 * Volume / NumberOfTubes / Length / PI) ^ 0.5
            Else
                Length = 4 * Volume / NumberOfTubes / PI / Diameter ^ 2
            End If

            For Each astr In AccumulationStreams

                'add data to array

                Dim tmparr(C.Count + 2) As Double

                tmparr(0) = j / AccumulationStreams.Count * Length

                Dim i As Integer = 1
                For Each kvp In C
                    tmparr(i) = astr.Phases(0).Compounds(kvp.Key).MolarFlow.GetValueOrDefault() / astr.GetVolumetricFlow()
                    i = i + 1
                Next

                tmparr(i) = astr.GetTemperature
                tmparr(i + 1) = astr.GetPressure

                Me.points.Add(tmparr)

                j += 1

            Next

            OutletTemperature = AccumulationStreams.Last.GetTemperature()

            DeltaT = OutletTemperature - ims1.GetTemperature()

            DeltaP = AccumulationStreams.Last.GetPressure() - ims1.GetPressure()

            DeltaQ = (AccumulationStreams.Last.GetMassEnthalpy() - ims1.GetMassEnthalpy()) * ims1.GetMassFlow()

            ' comp. conversions

            For Each sb As Compound In ims1.Phases(0).Compounds.Values
                If ComponentConversions.ContainsKey(sb.Name) AndAlso N00(sb.Name) > 0 Then
                    Dim n0 = ims1.Phases(0).Compounds(sb.Name).MolarFlow.GetValueOrDefault()
                    Dim nf = AccumulationStreams.Last.Phases(0).Compounds(sb.Name).MolarFlow.GetValueOrDefault()
                    ComponentConversions(sb.Name) = Abs(n0 - nf) / n0
                End If
            Next

        End Sub

        ''' <summary>
        ''' Performs the PFR calculation by integrating the reaction-rate ODEs along the reactor
        ''' volume, computing temperature, pressure, and composition profiles.
        ''' </summary>
        ''' <param name="args">Optional. If <c>True</c>, indicates a dynamic-mode call.</param>
        Public Overrides Sub Calculate(Optional ByVal args As Object = Nothing)

            ResetExpressionCache()

            'this reduces the volume step once a negative moalr amount is found by the ODE solver
            If Calculate_Internal(1.0, args) Then
                'reduce the volume step by a factor of 10
                If Calculate_Internal(0.1, args) Then
                    'at this stage, if we still keep getting negative molar amounts, 
                    'we stop solving the ODE and accept the solution since the error will be very small (hopefully)
                    Calculate_Internal(0.05, args)
                End If
            End If

        End Sub

        ''' <summary>
        ''' Internal calculation routine that integrates the PFR ODEs using the specified
        ''' volume-fraction scale factor.
        ''' </summary>
        ''' <param name="dVF">Volume fraction scale factor applied to the integration step.</param>
        ''' <param name="args">Optional. If <c>True</c>, indicates a dynamic-mode call.</param>
        ''' <returns><c>True</c> if the calculation converged successfully.</returns>
        Public Function Calculate_Internal(dVF As Double, Optional ByVal args As Object = Nothing) As Boolean

            If dV = 0.0 Then dV = 0.01

            Dim negative As Boolean = False

            Dim negativeflag As Boolean = False

            Dim dynamics As Boolean = False

            If args IsNot Nothing Then
                dynamics = True
                AccumulationStream = args
            End If

            Dim deltaV, deltaV0 As Double

            If dynamics Then
                deltaV = 1.0 / AccumulationStreams.Count
            Else
                deltaV = dV * dVF
            End If
            deltaV0 = deltaV

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Calculate", If(GraphicObject IsNot Nothing, GraphicObject.Tag, "Temporary Object") & " (" & GetDisplayName() & ")", GetDisplayName() & " Calculation Routine", True)

            IObj?.SetCurrent()

            IObj?.Paragraphs.Add("To run a simulation of a reactor, the user needs to define the chemical reactions which will take place in the reactor.</p>
                                This Is done through the&nbsp;<span style='font-weight bold;'>Reactions Manager, </span>accessible through <span style='font-weight: bold;'>Simulation Settings &gt; Basis &gt; Open Chemical Reactions Manager</span> or <span style='font-weight: bold;'>Tools &gt; Reactions Manager</span> menus (see separate documentation).<br><br>Reactions can be of&nbsp;<span style='font-weight: bold;'>Equilibrium</span>,<span style='font-weight: bold;'>&nbsp;Conversion</span>,<span style='font-weight: bold;'>&nbsp;Kinetic</span> or&nbsp;<span style='font-weight: bold;'>Heterogeneous Catalytic</span> types. One or more reactions can be&nbsp;combined to define
                                            a&nbsp;<span style='font-weight bold;'>Reaction Set</span>. The reactors then 'see' the reactions through the reaction sets.
                                <br><br><span style ='font-weight bold; font-style: italic;'>Equilibrium</span>
                                Reactions are defined by an equilibrium constant (K). The source Of
                                Information for the equilibrium constant can be a direct gibbs energy
                                calculation, an expression defined by the user Or a constant value.
                                Equilibrium Reactions can be used in Equilibrium And Gibbs reactors.<br><br><span style='font-weight bold; font-style: italic;'>Conversion</span>
                                            Reactions are defined by the amount of a base compound which Is
                                consumed in the reaction. This amount can be a fixed value Or a
                                Function of() the system temperature. Conversion reactions are supported
                                by the Conversion reactor.<br><br><span style='font-style: italic;'>Kinetic</span> reactions are reactions defined by a kinetic expression. These reactions are supported by the PFR and CSTR reactors. <br><br><span style='font-style: italic;'>Heterogeneous Catalytic</span> reactions&nbsp;in DWSIM must obey the <span style='font-style: italic;'>Langmuir&#8211;Hinshelwood</span> 
                                            mechanism, where compounds react over a solid catalyst surface. In this 
                                model, Reaction rates are a function of catalyst amount (i.e. mol/kg 
                                cat.s). These Reactions are supported by the PFR And CStr reactors.<p>")

            N00 = New Dictionary(Of String, Double)
            C0 = New Dictionary(Of String, Double)
            C = New Dictionary(Of String, Double)
            Ri = New Dictionary(Of String, Double)
            DHRi = New Dictionary(Of String, Double)
            DHRT = New List(Of Double)
            Kf = New ArrayList
            Kr = New ArrayList
            Rxi = New Dictionary(Of String, Double)

            Profile = New List(Of Tuple(Of Double, Double, Double, List(Of ProfileItem)))()

            Dim conv As New SystemsOfUnits.Converter
            Dim rxn As Reaction

            m_conversions = New Dictionary(Of String, Double)
            m_componentconversions = New Dictionary(Of String, Double)

            If Not dynamics Then points = New ArrayList

            If Not Me.GraphicObject.InputConnectors(0).IsAttached Then
                Throw New Exception(FlowSheet.GetTranslatedString("Nohcorrentedematriac16"))
            ElseIf Not Me.GraphicObject.OutputConnectors(0).IsAttached Then
                Throw New Exception(FlowSheet.GetTranslatedString("Nohcorrentedematriac15"))
            ElseIf Not Me.GraphicObject.InputConnectors(1).IsAttached Then
                Throw New Exception(FlowSheet.GetTranslatedString("Nohcorrentedeenerg17"))
            End If

            ims = DirectCast(FlowSheet.SimulationObjects(Me.GraphicObject.InputConnectors(0).AttachedConnector.AttachedFrom.Name), MaterialStream).Clone
            ims.DefinedFlow = FlowSpec.Mass

            If dynamics Then ims = AccumulationStream

            ims.SetPropertyPackage(PropertyPackage)
            PropertyPackage.CurrentMaterialStream = ims
            ims.SetFlowsheet(Me.FlowSheet)
            ims.PreferredFlashAlgorithmTag = Me.PreferredFlashAlgorithmTag

            If Not dynamics Then
                Dim voidFactor As Double = 1.0
                If CatalystLoading > 0.0 AndAlso CatalystVoidFraction > 0.0 Then
                    voidFactor = CatalystVoidFraction
                End If
                ResidenceTime = Volume * voidFactor / ims.Phases(0).Properties.volumetric_flow.GetValueOrDefault
            End If

            Me.Reactions.Clear()
            Me.ReactionsSequence.Clear()
            Me.Conversions.Clear()
            Me.ComponentConversions.Clear()
            Me.DeltaQ = 0.0#
            Me.DeltaT = 0.0#

            'update profile
            Dim clist As New List(Of ProfileItem)
            For Each comp In ims.Phases(0).Compounds.Values
                Dim pitem As New ProfileItem
                With pitem
                    .Compound = comp.Name
                    .MassFlow = comp.MassFlow.GetValueOrDefault()
                    .MolarFlow = comp.MolarFlow.GetValueOrDefault()
                    .MassFraction = comp.MassFraction.GetValueOrDefault()
                    .MolarFraction = comp.MoleFraction.GetValueOrDefault()
                    .MassConcentration = .MassFlow / ims.GetVolumetricFlow()
                    .MolarConcentration = .MolarFlow / ims.GetVolumetricFlow()
                End With
                clist.Add(pitem)
            Next

            Profile.Add(New Tuple(Of Double, Double, Double, List(Of ProfileItem))(0, ims.GetTemperature(), ims.GetPressure(), clist))

            'check active reactions (kinetic and heterogeneous only) in the reaction set
            'check if there are multiple reactions on different phases (unsupported)

            Dim rxp As ReactionPhase = ReactionPhase.Mixture

            Dim hasHetCatReaction As Boolean = False

            For Each rxnsb As ReactionSetBase In FlowSheet.ReactionSets(Me.ReactionSetID).Reactions.Values
                rxn = FlowSheet.Reactions(rxnsb.ReactionID)
                If Not rxn.Components.ContainsKey(rxn.BaseReactant) Then
                    Throw New Exception(L10n.T("A base reactant isn't defined for reaction '{0}'.", rxn.Name))
                End If
                If rxn.ReactionType = ReactionType.Kinetic And rxnsb.IsActive Then
                    Me.Reactions.Add(rxnsb.ReactionID)
                    If rxp = ReactionPhase.Mixture Then rxp = rxn.ReactionPhase
                    If rxp <> rxn.ReactionPhase Then
                        Throw New Exception(FlowSheet.GetTranslatedString("MultipleReactionPhasesNotSupported"))
                    End If
                ElseIf rxn.ReactionType = ReactionType.Heterogeneous_Catalytic And rxnsb.IsActive Then
                    hasHetCatReaction = True
                    Me.Reactions.Add(rxnsb.ReactionID)
                    If rxp = ReactionPhase.Mixture Then rxp = rxn.ReactionPhase
                    If rxp <> rxn.ReactionPhase Then
                        Throw New Exception(FlowSheet.GetTranslatedString("MultipleReactionPhasesNotSupported"))
                    End If
                End If
            Next

            'order reactions
            Dim i As Integer
            i = 0
            Dim maxrank As Integer = 0
            For Each rxnsb As ReactionSetBase In FlowSheet.ReactionSets(Me.ReactionSetID).Reactions.Values
                If rxnsb.Rank > maxrank And Me.Reactions.Contains(rxnsb.ReactionID) Then maxrank = rxnsb.Rank
            Next

            'ordering of parallel reactions
            i = 0
            Dim arr As New List(Of String)
            Do
                arr = New List(Of String)
                For Each rxnsb As ReactionSetBase In FlowSheet.ReactionSets(Me.ReactionSetID).Reactions.Values
                    If rxnsb.Rank = i And Me.Reactions.Contains(rxnsb.ReactionID) Then arr.Add(rxnsb.ReactionID)
                Next
                If arr.Count > 0 Then Me.ReactionsSequence.Add(arr)
                i = i + 1
            Loop Until i = maxrank + 1

            Dim N0 As New Dictionary(Of String, Double)
            Dim N As New Dictionary(Of String, Double)
            Dim Nnr As New Dictionary(Of String, Double)
            N00.Clear()

            Dim DHr, Hr, Hr0, Hp, T, T0, P, P0, Qf, Q, W As Double
            Dim BC As String = ""
            Dim tmp As IFlashCalculationResult
            Dim maxXarr As New ArrayList

            'Reactants Enthalpy (kJ/kg * kg/s = kW) (ISOTHERMIC)
            W = ims.Phases(0).Properties.massflow.GetValueOrDefault
            Hr0 = ims.Phases(0).Properties.enthalpy.GetValueOrDefault * W
            T0 = ims.Phases(0).Properties.temperature.GetValueOrDefault
            P0 = ims.Phases(0).Properties.pressure.GetValueOrDefault

            'conversion factors for different basis other than molar concentrations
            Dim convfactors As New Dictionary(Of String, Double)

            RxiT.Clear()
            DHRi.Clear()
            DHRT.Clear()

            'do the calculations on each deltaV

            Dim currvol As Double = 0.0#
            Dim prevvol As Double = 0.0#

            Dim nloops As Integer = 1.0 / deltaV

            Dim counter As Integer = 0

            Dim Tant As Double

            ' Heat exchange tracking variables
            Dim _coolantTempProfile As Double() = Nothing
            Dim _totalHeatExchanged As Double = 0.0
            Dim _counterCurrentConverged As Boolean = False
            Dim _counterCurrentIter As Integer = 0
            Dim _maxCounterCurrentIter As Integer = 50
            Dim _counterCurrentTolerance As Double = 0.1 ' K
            Dim _savedImsState As MaterialStream = Nothing

            If ReactorOperationMode = OperationMode.HeatExchange Then
                Dim nSteps As Integer = CInt(1.0 / deltaV) + 2
                _coolantTempProfile = New Double(nSteps - 1) {}

                ' Calculate heat exchange area for results
                If HeatExchangeAreaCalculationMode = HeatExchangeAreaMode.AutoFromGeometry Then
                    CalculatedHeatExchangeArea = Math.PI * Diameter * Length * NumberOfTubes
                Else
                    CalculatedHeatExchangeArea = HeatExchangeArea
                End If

                If HeatExchangeCoolantFlowDirection = HeatExchangeCoolantMode.ConstantTemperature Then
                    ' Fill with constant temperature
                    For idx = 0 To nSteps - 1
                        _coolantTempProfile(idx) = CoolantInletTemperature
                    Next
                ElseIf HeatExchangeCoolantFlowDirection = HeatExchangeCoolantMode.CoCurrent Then
                    ' Coolant enters at same end as process fluid
                    _coolantTempProfile(0) = CoolantInletTemperature
                Else
                    ' Counter-current: coolant enters at reactor outlet end
                    ' Initial guess: linear profile between inlet and inlet (will iterate)
                    For idx = 0 To nSteps - 1
                        _coolantTempProfile(idx) = CoolantInletTemperature
                    Next
                    ' Save initial state for counter-current iterations
                    _savedImsState = DirectCast(ims.CloneXML(), MaterialStream)
                    _savedImsState.SetPropertyPackage(PropertyPackage)
                    _savedImsState.SetFlowsheet(Me.FlowSheet)
                End If
            End If

            ' Counter-current outer iteration loop
            Do

                Do

                    IObj?.SetCurrent

                    Dim IObj2 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                    Inspector.Host.CheckAndAdd(IObj2, "", "Calculate", String.Format("PFR Volume Step Calculation (V = {0} m3)", currvol), "", True)

                    IObj2?.SetCurrent()

                    IObj2?.Paragraphs.Add(String.Format("This is the calculation routine for convergence of the compound concentrations/amounts at volume step {0}/{1} m3.", currvol, Volume))

                    _IObj = IObj2

                    C = New Dictionary(Of String, Double)
                    C0 = New Dictionary(Of String, Double)

                    Kf = New ArrayList(Me.Reactions.Count)
                    Kr = New ArrayList(Me.Reactions.Count)

                    T = ims.Phases(0).Properties.temperature.GetValueOrDefault
                    P = ims.Phases(0).Properties.pressure.GetValueOrDefault

                    Q = ims.Phases(0).Properties.volumetric_flow.GetValueOrDefault

                    If Me.Reactions.Count > 0 Then
                        Qf = GetReactionPhaseVolumetricFlow(FlowSheet.Reactions(Me.Reactions(0)).ReactionPhase)
                    End If

                    'Reactants Enthalpy (kJ/kg * kg/s = kW)
                    Hr = ims.Phases(0).Properties.enthalpy.GetValueOrDefault * W

                    Ri.Clear()
                    Rxi.Clear()

                    'loop through reactions

                    For Each ar In Me.ReactionsSequence

                        T = ims.Phases(0).Properties.temperature.GetValueOrDefault
                        P = ims.Phases(0).Properties.pressure.GetValueOrDefault

                        Q = ims.Phases(0).Properties.volumetric_flow.GetValueOrDefault

                        If Me.Reactions.Count > 0 Then
                            Qf = GetReactionPhaseVolumetricFlow(FlowSheet.Reactions(Me.Reactions(0)).ReactionPhase)
                        End If

                        i = 0
                        DHr = 0

                        N0.Clear()
                        N.Clear()
                        Nnr.Clear()
                        C.Clear()
                        C0.Clear()

                        Do

                            'process reaction i
                            rxn = FlowSheet.Reactions(ar(i))

                            Dim m0 As Double = 0.0#
                            Dim m0nr As Double = 0.0#

                            'initial mole flows
                            For Each sb As ReactionStoichBase In rxn.Components.Values

                                Select Case rxn.ReactionPhase
                                    Case ReactionPhase.Liquid
                                        m0 = ims.Phases(1).Compounds(sb.CompName).MolarFlow.GetValueOrDefault
                                    Case ReactionPhase.Vapor
                                        m0 = ims.Phases(2).Compounds(sb.CompName).MolarFlow.GetValueOrDefault
                                    Case ReactionPhase.Mixture
                                        m0 = ims.Phases(0).Compounds(sb.CompName).MolarFlow.GetValueOrDefault
                                    Case ReactionPhase.Liquid_Solid
                                        m0 = ims.Phases(1).Compounds(sb.CompName).MolarFlow.GetValueOrDefault + ims.Phases(7).Compounds(sb.CompName).MolarFlow.GetValueOrDefault
                                    Case ReactionPhase.Vapor_Solid
                                        m0 = ims.Phases(2).Compounds(sb.CompName).MolarFlow.GetValueOrDefault + ims.Phases(7).Compounds(sb.CompName).MolarFlow.GetValueOrDefault
                                End Select

                                Dim mtotal = ims.Phases(0).Compounds(sb.CompName).MolarFlow.GetValueOrDefault

                                'a flash's phase flows add up to the stream's only within its tolerance, so the reacting
                                'phase can carry a hair more of a compound than the whole stream: the step then starts from
                                'the stream's flow, and the reacting and non-reacting parts always add up to it
                                If m0 > mtotal Then m0 = mtotal

                                m0nr = mtotal - m0

                                'a compound the phase doesn't carry starts from a tiny flow so that the rate sees a
                                'concentration; the non-reacting part gives it back, so the step doesn't create it
                                If m0 = 0.0# Then
                                    m0 = 0.0000000001
                                    m0nr -= 0.0000000001
                                End If

                                If Not N0.ContainsKey(sb.CompName) Then
                                    N0.Add(sb.CompName, m0)
                                    Nnr.Add(sb.CompName, m0nr)
                                    N.Add(sb.CompName, N0(sb.CompName))
                                    C0.Add(sb.CompName, N0(sb.CompName) / Qf)
                                    C.Add(sb.CompName, N0(sb.CompName) / Qf)
                                Else
                                    N0(sb.CompName) = m0
                                    Nnr(sb.CompName) = m0nr
                                    N(sb.CompName) = N0(sb.CompName)
                                    C0(sb.CompName) = N0(sb.CompName) / Qf
                                    C(sb.CompName) = N0(sb.CompName) / Qf
                                End If

                                If Not N00.ContainsKey(sb.CompName) Then
                                    N00.Add(sb.CompName, N0(sb.CompName))
                                End If

                            Next

                            Kf.Add(0.0#)
                            Kr.Add(0.0#)

                            i += 1

                        Loop Until i = ar.Count

                        If points IsNot Nothing AndAlso points.Count = 0 AndAlso Not dynamics Then

                            'add data to array

                            Dim tmparr0(C0.Count + 2) As Double
                            tmparr0(0) = 0.0
                            i = 1
                            For Each d As Double In Me.C0.Values
                                tmparr0(i) = d
                                i = i + 1
                            Next
                            tmparr0(i) = T0
                            tmparr0(i + 1) = P0

                            Me.points.Add(tmparr0)

                        End If

                        'SOLVE ODEs

                        Me.activeAL = Me.ReactionsSequence.IndexOf(ar)

                        Dim vc(N.Count - 1), vc0(N.Count - 1) As Double
                        i = 0
                        For Each d As Double In N.Values
                            vc(i) = d
                            vc0(i) = vc(i)
                            i = i + 1
                        Next

                        Dim vfrac As Double = 1.0

                        If CatalystLoading > 0 And CatalystVoidFraction > 0 And hasHetCatReaction Then
                            vfrac = CatalystVoidFraction
                        End If

                        'converge temperature

                        Dim esolv As IExternalODESolver = Nothing
                        If FlowSheet.ExternalSolvers.ContainsKey(ExternalSolverID) Then
                            esolv = FlowSheet.ExternalSolvers(ExternalSolverID)
                        End If

                        Do

                            Qf = GetReactionPhaseVolumetricFlow(FlowSheet.Reactions(Me.Reactions(0)).ReactionPhase)

                            deltaV = deltaV0

                            currentdV = deltaV

                            If Not negativeflag Then

                                ' progressively decrease volume step until non-negative concentrations are found.

                                For nncounter = 1 To 30

                                    Dim solutions As New List(Of Double())

                                    If esolv IsNot Nothing Then
                                        esolv.InitializeODEs(Function(x, y)
                                                                 Dim dy = ODEFunc(x, y)
                                                                 Return dy
                                                             End Function, N.Count, 0.0, vc0)
                                        IObj2?.SetCurrent
                                        If dynamics Then
                                            esolv.Solve(vc0, 0.0#, 0.01 * deltaV * vfrac * Volume, deltaV * vfrac * Volume,
                                                        Sub(x As Double, y As Double())
                                                            vc = y
                                                            solutions.Add(vc)
                                                        End Sub, 0.00000001)
                                        Else
                                            esolv.Solve(vc0, 0.0#, 0.01 * deltaV * vfrac * Volume, deltaV * vfrac * Volume,
                                                        Sub(x As Double, y As Double())
                                                            vc = y
                                                            solutions.Add(vc)
                                                        End Sub, 0.00000001)
                                        End If
                                        vc = solutions.Where(Function(r) Not r.HasNegative()).Last()

                                    Else

                                        Select Case InternalSolver
                                            Case 0
                                                Dim odesolver = New DotNumerics.ODE.OdeImplicitRungeKutta5()
                                                odesolver.InitializeODEs(AddressOf ODEFunc, N.Count, 0.0, vc0)
                                                IObj2?.SetCurrent
                                                If dynamics Then
                                                    odesolver.Solve(vc0, 0.0#, 0.01 * deltaV * vfrac * Volume, deltaV * vfrac * Volume,
                                                                    Sub(x As Double, y As Double())
                                                                        vc = y
                                                                        solutions.Add(vc)
                                                                    End Sub)
                                                Else
                                                    odesolver.Solve(vc0, 0.0#, 0.01 * deltaV * vfrac * Volume, deltaV * vfrac * Volume,
                                                                    Sub(x As Double, y As Double())
                                                                        vc = y
                                                                        solutions.Add(vc)
                                                                    End Sub)
                                                End If
                                                vc = solutions.Where(Function(r) Not r.HasNegative()).Last()
                                                If vc.Equals(solutions.First) Then vc = solutions.Last()
                                            Case 1
                                                Dim odesolver = New DotNumerics.ODE.OdeExplicitRungeKutta45()
                                                odesolver.InitializeODEs(AddressOf ODEFunc, N.Count, 0.0, vc0)
                                                IObj2?.SetCurrent
                                                If dynamics Then
                                                    odesolver.Solve(vc0, 0.0#, 0.01 * deltaV * vfrac * Volume, deltaV * vfrac * Volume,
                                                                    Sub(x As Double, y As Double())
                                                                        vc = y
                                                                        solutions.Add(vc)
                                                                    End Sub)
                                                Else
                                                    odesolver.Solve(vc0, 0.0#, 0.01 * deltaV * vfrac * Volume, deltaV * vfrac * Volume,
                                                                    Sub(x As Double, y As Double())
                                                                        vc = y
                                                                        solutions.Add(vc)
                                                                    End Sub)
                                                End If
                                                vc = solutions.Where(Function(r) Not r.HasNegative()).Last()
                                                If vc.Equals(solutions.First) Then vc = solutions.Last()
                                            Case 2
                                                Dim odesolver = New DotNumerics.ODE.OdeAdamsMoulton()
                                                odesolver.InitializeODEs(AddressOf ODEFunc, N.Count, 0.0, vc0)
                                                IObj2?.SetCurrent
                                                If dynamics Then
                                                    odesolver.Solve(vc0, 0.0#, 0.01 * deltaV * vfrac * Volume, deltaV * vfrac * Volume,
                                                                    Sub(x As Double, y As Double())
                                                                        vc = y
                                                                        solutions.Add(vc)
                                                                    End Sub)
                                                Else
                                                    odesolver.Solve(vc0, 0.0#, 0.01 * deltaV * vfrac * Volume, deltaV * vfrac * Volume,
                                                                    Sub(x As Double, y As Double())
                                                                        vc = y
                                                                        solutions.Add(vc)
                                                                    End Sub)
                                                End If
                                                vc = solutions.Where(Function(r) Not r.HasNegative()).Last()
                                                If vc.Equals(solutions.First) Then vc = solutions.Last()
                                            Case 3
                                                Dim odesolver = New DotNumerics.ODE.OdeGearsBDF()
                                                odesolver.InitializeODEs(AddressOf ODEFunc, N.Count, 0.0, vc0)
                                                IObj2?.SetCurrent
                                                If dynamics Then
                                                    odesolver.Solve(vc0, 0.0#, 0.01 * deltaV * vfrac * Volume, deltaV * vfrac * Volume,
                                                                    Sub(x As Double, y As Double())
                                                                        vc = y
                                                                        solutions.Add(vc)
                                                                    End Sub)
                                                Else
                                                    odesolver.Solve(vc0, 0.0#, 0.01 * deltaV * vfrac * Volume, deltaV * vfrac * Volume,
                                                                    Sub(x As Double, y As Double())
                                                                        vc = y
                                                                        solutions.Add(vc)
                                                                    End Sub)
                                                End If
                                                vc = solutions.Where(Function(r) Not r.HasNegative()).Last()
                                                If vc.Equals(solutions.First) Then vc = solutions.Last()
                                            Case 4
                                                Dim options As New Options
                                                options.InitialStep = 0.01 * deltaV * Volume * vfrac
                                                options.MinStep = 0.0000000001
                                                options.MaxStep = 0.1 * deltaV * Volume * vfrac
                                                Dim results = Microsoft.Research.Oslo.Ode.RK45(0.0, vc0,
                                                                                              Function(x, yv)
                                                                                                  Dim dy = ODEFunc(x, yv.ToArray())
                                                                                                  Return New Vector(dy)
                                                                                              End Function, options).SolveTo(deltaV * vfrac * Volume).ToArray()
                                                vc = results.Where(Function(r) Not r.X.ToArray().HasNegative()).Last().X.ToArray()
                                                If vc.Equals(results.First().X.ToArray()) Then vc = results.Last().X.ToArray()
                                        End Select

                                    End If

                                    ODEFunc(0, vc)

                                    If Double.IsNaN(vc.Sum) Then Throw New Exception(FlowSheet.GetTranslatedString("PFRMassBalanceError"))

                                    negative = False
                                    For i = 0 To vc.Count - 1
                                        If vc(i) < 0.0 Then
                                            If Math.Abs(vc(i)) > 0.000001 Then
                                                negative = True
                                                negativeflag = True
                                            Else
                                                vc(i) = 0.0
                                            End If
                                        End If
                                    Next

                                    If Not negative Then
                                        negativeflag = False
                                        Exit For
                                    End If

                                    deltaV /= 2

                                Next

                                If negative Then
                                    Throw New Exception(FlowSheet.GetTranslatedString("PFRMassBalanceError") &
                                                        String.Format(" Error details: ODE solver calculated negative molar flows at volume step {0}/{1} m3.", currvol, Volume))
                                End If

                            Else

                                ODEFunc(0, vc)

                            End If

                            C.Clear()
                            i = 0
                            For Each sb As KeyValuePair(Of String, Double) In C0
                                C(sb.Key) = vc(i) / Qf
                                i = i + 1
                            Next

                            i = 0
                            Do

                                'process reaction i
                                rxn = FlowSheet.Reactions(ar(i))

                                For Each sb As ReactionStoichBase In rxn.Components.Values

                                    ''comp. conversions
                                    If Not Me.ComponentConversions.ContainsKey(sb.CompName) Then
                                        Me.ComponentConversions.Add(sb.CompName, 0)
                                    End If

                                Next

                                i += 1

                            Loop Until i = ar.Count

                            i = 0
                            For Each sb As String In C.Keys
                                N(sb) = vc(i)
                                i += 1
                            Next

                            DHr = 0.0#
                            For Each sb As Compound In ims.Phases(0).Compounds.Values
                                If N.ContainsKey(sb.Name) Then
                                    DHr += sb.ConstantProperties.IG_Enthalpy_of_Formation_25C * sb.ConstantProperties.Molar_Weight * (N(sb.Name) - N0(sb.Name)) / 1000
                                End If
                            Next

                            'update mole flows/fractions
                            Dim Nsum As Double = 0.0#
                            'compute new mole flows
                            For Each s2 As Compound In ims.Phases(0).Compounds.Values
                                If N.ContainsKey(s2.Name) Then
                                    Nsum += Math.Max(0.0#, N(s2.Name) + Nnr(s2.Name))
                                Else
                                    Nsum += s2.MolarFlow.GetValueOrDefault
                                End If
                            Next
                            For Each s2 As Compound In ims.Phases(0).Compounds.Values
                                If N.ContainsKey(s2.Name) Then
                                    s2.MoleFraction = Math.Max(0.0#, N(s2.Name) + Nnr(s2.Name)) / Nsum
                                    s2.MolarFlow = Math.Max(0.0#, N(s2.Name) + Nnr(s2.Name))
                                Else
                                    s2.MoleFraction = ims.Phases(0).Compounds(s2.Name).MolarFlow.GetValueOrDefault / Nsum
                                    s2.MolarFlow = ims.Phases(0).Compounds(s2.Name).MolarFlow.GetValueOrDefault
                                End If
                            Next

                            ims.Phases(0).Properties.massflow = Nothing
                            ims.Phases(0).Properties.molarflow = Nsum

                            Dim mmm As Double = 0
                            Dim mf As Double = 0
                            For Each s3 As Compound In ims.Phases(0).Compounds.Values
                                mmm += s3.MoleFraction.GetValueOrDefault * s3.ConstantProperties.Molar_Weight
                            Next
                            For Each s3 As Compound In ims.Phases(0).Compounds.Values
                                s3.MassFraction = s3.MoleFraction.GetValueOrDefault * s3.ConstantProperties.Molar_Weight / mmm
                                s3.MassFlow = s3.MassFraction.GetValueOrDefault * ims.Phases(0).Properties.massflow.GetValueOrDefault
                                mf += s3.MassFlow.GetValueOrDefault
                            Next

                            'do a flash calc (calculate final temperature/enthalpy)

                            PropertyPackage.CurrentMaterialStream = ims

                            Tant = T

                            Select Case Me.ReactorOperationMode

                                Case OperationMode.NonIsothermalNonAdiabatic

                                    Dim esval = GetInletEnergyStream(1).EnergyFlow.GetValueOrDefault()

                                    'Products Enthalpy (kJ/kg * kg/s = kW)

                                    Hp = Hr - DHr + esval * deltaV

                                    IObj2?.SetCurrent()

                                    tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P, Hp / W, T)
                                    Dim Tout As Double = tmp.CalculatedTemperature.GetValueOrDefault

                                    ims.Phases(0).Properties.temperature = Tout
                                    ims.Phases(0).Properties.enthalpy = Hp / W

                                    T = Tout

                                    ims.SpecType = StreamSpec.Pressure_and_Enthalpy


                                Case OperationMode.Adiabatic

                                    Me.DeltaQ = 0.0#

                                    'Products Enthalpy (kJ/kg * kg/s = kW)

                                    Hp = Hr - DHr

                                    IObj2?.SetCurrent()

                                    tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P, Hp / W, T)
                                    Dim Tout As Double = tmp.CalculatedTemperature.GetValueOrDefault

                                    Me.DeltaT = Tout - T

                                    ims.Phases(0).Properties.temperature = Tout
                                    ims.Phases(0).Properties.enthalpy = Hp / W

                                    T = (T + Tout) / 2

                                    ims.SpecType = StreamSpec.Pressure_and_Enthalpy

                                Case OperationMode.Isothermic

                                    ims.SpecType = StreamSpec.Temperature_and_Pressure

                                Case OperationMode.OutletTemperature

                                    DeltaT = OutletTemperature - T0

                                    ims.Phases(0).Properties.temperature += DeltaT * deltaV

                                    T = ims.Phases(0).Properties.temperature.GetValueOrDefault
                                    Tant = T

                                    ims.SpecType = StreamSpec.Temperature_and_Pressure

                                Case OperationMode.HeatExchange

                                    ' Calculate local heat transfer area for this volume step
                                    Dim dA As Double
                                    If HeatExchangeAreaCalculationMode = HeatExchangeAreaMode.AutoFromGeometry Then
                                        dA = Math.PI * Diameter * Length * deltaV * NumberOfTubes
                                    Else
                                        dA = HeatExchangeArea * deltaV
                                    End If

                                    ' Get coolant temperature at this position
                                    Dim Tc_local As Double
                                    If HeatExchangeCoolantFlowDirection = HeatExchangeCoolantMode.ConstantTemperature Then
                                        Tc_local = CoolantInletTemperature
                                    ElseIf HeatExchangeCoolantFlowDirection = HeatExchangeCoolantMode.CoCurrent Then
                                        Tc_local = _coolantTempProfile(counter)
                                    Else ' CounterCurrent
                                        Tc_local = _coolantTempProfile(counter)
                                    End If

                                    ' Auto-calculate internal and external HTCs if enabled
                                    If CalculateInternalHTC Then
                                        Dim rho_p As Double = ims.Phases(0).Properties.density.GetValueOrDefault
                                        Dim mu_p As Double = ims.Phases(0).Properties.viscosity.GetValueOrDefault
                                        Dim Cp_p As Double = ims.Phases(0).Properties.heatCapacityCp.GetValueOrDefault * 1000 ' kJ/kg.K -> J/kg.K
                                        Dim k_p As Double = ims.Phases(0).Properties.thermalConductivity.GetValueOrDefault
                                        Dim isHeating As Boolean = (Tc_local > T)
                                        CalculatedInternalHTC = DittusBoelterHTC(Diameter, rho_p, mu_p, Cp_p, k_p, W, NumberOfTubes, isHeating)
                                    End If
                                    If CalculateExternalHTC Then
                                        Dim D_outer As Double = Diameter + 2.0 * WallThickness
                                        Dim rho_c As Double = CoolantDensity
                                        Dim mu_c As Double = CoolantViscosity
                                        Dim Cp_c As Double = CoolantSpecificHeat ' already J/kg.K
                                        Dim k_c As Double = CoolantThermalConductivity
                                        Dim mFlow_c As Double = CoolantMassFlowRate
                                        If UseUtilityStream AndAlso Me.GraphicObject.InputConnectors.Count > 2 Then
                                            Dim utilStr = GetInletMaterialStream(2)
                                            If utilStr IsNot Nothing Then
                                                rho_c = utilStr.GetPhase("Mixture").Properties.density.GetValueOrDefault
                                                mu_c = utilStr.GetPhase("Mixture").Properties.viscosity.GetValueOrDefault
                                                Cp_c = utilStr.GetPhase("Mixture").Properties.heatCapacityCp.GetValueOrDefault * 1000
                                                k_c = utilStr.GetPhase("Mixture").Properties.thermalConductivity.GetValueOrDefault
                                                mFlow_c = utilStr.GetMassFlow()
                                            End If
                                        End If
                                        CalculatedExternalHTC = AnnularJacketHTC(D_outer, JacketDiameter, rho_c, mu_c, Cp_c, k_c, mFlow_c)
                                    End If

                                    ' Compute effective HTC (temperature-dependent if using wall properties)
                                    Dim U_eff As Double = If(UseWallProperties, ComputeEffectiveHTC(T), OverallHeatTransferCoefficient)
                                    CalculatedOverallHTC = U_eff

                                    ' Q = U * A * (Tc - T) in Watts, convert to kW
                                    Dim Q_local As Double = U_eff * dA * (Tc_local - T) / 1000.0

                                    ' Update coolant temperature for co-current flow
                                    If HeatExchangeCoolantFlowDirection = HeatExchangeCoolantMode.CoCurrent Then
                                        Dim mCp As Double = CoolantMassFlowRate * CoolantSpecificHeat
                                        If UseUtilityStream AndAlso Me.GraphicObject.InputConnectors.Count > 2 Then
                                            Dim utilStream = GetInletMaterialStream(2)
                                            If utilStream IsNot Nothing Then
                                                mCp = utilStream.GetMassFlow() * utilStream.GetPhase("Mixture").Properties.heatCapacityCp.GetValueOrDefault * 1000
                                            End If
                                        End If
                                        If mCp > 0 Then
                                            _coolantTempProfile(counter + 1) = Tc_local - Q_local * 1000.0 / mCp
                                        End If
                                    End If

                                    ' Products Enthalpy (kJ/kg * kg/s = kW)
                                    Hp = Hr - DHr + Q_local

                                    _totalHeatExchanged += Q_local

                                    IObj2?.SetCurrent()

                                    tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P, Hp / W, T)
                                    Dim ToutHX As Double = tmp.CalculatedTemperature.GetValueOrDefault

                                    ims.Phases(0).Properties.temperature = ToutHX
                                    ims.Phases(0).Properties.enthalpy = Hp / W

                                    T = ToutHX

                                    ims.SpecType = StreamSpec.Pressure_and_Enthalpy

                            End Select

                            IObj2?.SetCurrent()
                            ims.PropertyPackage.CurrentMaterialStream = ims
                            ims.Calculate(True, True)

                        Loop Until Abs(T - Tant) < 0.5

                        DHRT.Add(DHr)

                    Next

                    'Volume = PI * Diameter ^ 2 / 4 * Length
                    If ReactorSizingType = SizingType.Length Then
                        Diameter = (4 * Volume / NumberOfTubes / Length / PI) ^ 0.5
                    Else
                        Length = 4 * Volume / NumberOfTubes / PI / Diameter ^ 2
                    End If

                    If Not dynamics Then

                        'update profile
                        clist = New List(Of ProfileItem)
                        For Each comp In ims.Phases(0).Compounds.Values
                            Dim pitem As New ProfileItem
                            With pitem
                                .Compound = comp.Name
                                .MassFlow = comp.MassFlow.GetValueOrDefault()
                                .MolarFlow = comp.MolarFlow.GetValueOrDefault()
                                .MassFraction = comp.MassFraction.GetValueOrDefault()
                                .MolarFraction = comp.MoleFraction.GetValueOrDefault()
                                .MassConcentration = .MassFlow / ims.GetVolumetricFlow()
                                .MolarConcentration = .MolarFlow / ims.GetVolumetricFlow()
                            End With
                            clist.Add(pitem)
                        Next

                        Profile.Add(New Tuple(Of Double, Double, Double, List(Of ProfileItem))((currvol + deltaV * Volume) / Volume * Length, T, P, clist))

                        'add data to array
                        Dim tmparr(C.Count + 2) As Double
                        tmparr(0) = (currvol + deltaV * Volume) / Volume * Length
                        i = 1
                        For Each d As Double In Me.C.Values
                            tmparr(i) = d
                            i = i + 1
                        Next
                        tmparr(i) = T
                        tmparr(i + 1) = P

                        Me.points.Add(tmparr)

                    End If

                    Dim Qvin, Qlin, Qsin, eta_v, eta_l, rho_v, rho_l, tens, rho, eta, xv, xl, phi, eta_r As Double

                    With ims
                        rho = .Phases(0).Properties.density.GetValueOrDefault
                        eta = .Phases(0).Properties.viscosity.GetValueOrDefault
                        Qlin = .Phases(3).Properties.volumetric_flow.GetValueOrDefault + .Phases(4).Properties.volumetric_flow.GetValueOrDefault
                        Qsin = .Phases(7).Properties.volumetric_flow.GetValueOrDefault
                        rho_l = .Phases(1).Properties.density.GetValueOrDefault
                        eta_l = .Phases(1).Properties.viscosity.GetValueOrDefault
                        tens = .Phases(0).Properties.surfaceTension.GetValueOrDefault
                        Qvin = .Phases(2).Properties.volumetric_flow.GetValueOrDefault
                        rho_v = .Phases(2).Properties.density.GetValueOrDefault
                        eta_v = .Phases(2).Properties.viscosity.GetValueOrDefault
                        xv = .Phases(2).Properties.massfraction.GetValueOrDefault
                        xl = .Phases(1).Properties.massfraction.GetValueOrDefault
                        phi = Qsin / Qlin
                    End With

                    Qvin /= NumberOfTubes
                    Qlin /= NumberOfTubes
                    Qsin /= NumberOfTubes

                    If SlurryViscosityMode = 1 Then
                        'Yoshida et al (https://www.aidic.it/cet/13/32/349.pdf)
                        eta_r = 1.0 + 3.0 * phi / (1.0 - phi / 0.52)
                        eta_l *= eta_r
                    End If

                    eta = eta_l * xl + eta_v * xv

                    Dim L As Double = deltaV * Length

                    If UseUserDefinedPressureDrop Then

                        P -= UserDefinedPressureDrop * deltaV

                    Else

                        If CatalystLoading > 0.0 And hasHetCatReaction Then

                            'has catalyst, use Ergun equation for pressure drop in reactor beds

                            Dim vel As Double = (Qlin + Qvin + Qsin) / (PI * Diameter ^ 2 / 4)
                            Dim dp As Double = CatalystParticleDiameter * CatalystParticleSphericity
                            Dim ev As Double = CatalystVoidFraction

                            Dim pdrop As Double = 150 * eta * L / dp ^ 2 * (1 - ev) ^ 2 / ev ^ 3 * vel + 1.75 * L * rho / dp * (1 - ev) / ev ^ 3 * vel ^ 2

                            P -= pdrop

                        Else

                            'calculate pressure drop using Beggs and Brill correlation

                            Dim resv As Object()
                            Dim fpp As New FlowPackages.BeggsBrill
                            Dim tipofluxo As String, holdup, dpf, dph, dpt As Double

                            resv = fpp.CalculateDeltaP(Diameter, L, 0.0#, 0.000045, Qvin * 24 * 3600, (Qlin + Qsin) * 24 * 3600, eta_v * 1000, eta_l * 1000, rho_v, rho_l, tens)

                            tipofluxo = resv(0)
                            holdup = resv(1)
                            dpf = resv(2)
                            dph = resv(3)
                            dpt = resv(4)

                            P -= dpf

                        End If

                    End If

                    If P < 0 Then Throw New Exception(FlowSheet.GetTranslatedString("PFRNegativePressureError"))

                    ims.Phases(0).Properties.pressure = P

                    FlowSheet.CheckStatus()

                    If dynamics Then Exit Do

                    prevvol = currvol
                    currvol += deltaV * Volume

                    counter += 1

                    If currvol + deltaV * Volume > Volume Then
                        deltaV0 = (Volume - currvol) / Volume
                    End If

                Loop Until currvol >= Volume

                ' Counter-current convergence check and outer iteration
                If ReactorOperationMode = OperationMode.HeatExchange AndAlso
                   HeatExchangeCoolantFlowDirection = HeatExchangeCoolantMode.CounterCurrent Then

                    ' For counter-current: coolant enters at reactor outlet (last step),
                    ' so _coolantTempProfile(nloops) = CoolantInletTemperature.
                    ' After forward integration, we have reactor T at each step.
                    ' Now compute coolant profile backwards from outlet to inlet.
                    Dim nSteps As Integer = CInt(1.0 / deltaV) + 2
                    Dim mCp As Double = CoolantMassFlowRate * CoolantSpecificHeat
                    If UseUtilityStream AndAlso Me.GraphicObject.InputConnectors.Count > 2 Then
                        Dim utilStream = GetInletMaterialStream(2)
                        If utilStream IsNot Nothing Then
                            mCp = utilStream.GetMassFlow() * utilStream.GetPhase("Mixture").Properties.heatCapacityCp.GetValueOrDefault * 1000
                        End If
                    End If

                    ' Build new coolant profile from reactor outlet backwards
                    Dim newCoolantProfile As Double() = New Double(nSteps - 1) {}
                    Dim nloopsCC As Integer = CInt(1.0 / deltaV)
                    newCoolantProfile(nloopsCC) = CoolantInletTemperature ' coolant enters at reactor outlet

                    ' We need the reactor temperature at each step - use the profile we just computed
                    ' The reactor profile temperatures are in the Profile list
                    For step_idx = nloopsCC - 1 To 0 Step -1
                        Dim dA As Double
                        If HeatExchangeAreaCalculationMode = HeatExchangeAreaMode.AutoFromGeometry Then
                            dA = Math.PI * Diameter * Length * deltaV * NumberOfTubes
                        Else
                            dA = HeatExchangeArea * deltaV
                        End If
                        ' Reactor T at this step from profile (step_idx corresponds to profile index + 1)
                        Dim T_react As Double
                        If Profile IsNot Nothing AndAlso step_idx + 1 < Profile.Count Then
                            T_react = Profile(step_idx + 1).Item2
                        Else
                            T_react = T0
                        End If
                        ' Auto-calculate HTCs for counter-current pass
                        If CalculateInternalHTC Then
                            Dim rho_p As Double = ims.Phases(0).Properties.density.GetValueOrDefault
                            Dim mu_p As Double = ims.Phases(0).Properties.viscosity.GetValueOrDefault
                            Dim Cp_p As Double = ims.Phases(0).Properties.heatCapacityCp.GetValueOrDefault * 1000
                            Dim k_p As Double = ims.Phases(0).Properties.thermalConductivity.GetValueOrDefault
                            Dim isHeating As Boolean = (newCoolantProfile(step_idx + 1) > T_react)
                            CalculatedInternalHTC = DittusBoelterHTC(Diameter, rho_p, mu_p, Cp_p, k_p, W, NumberOfTubes, isHeating)
                        End If
                        If CalculateExternalHTC Then
                            Dim D_outer_cc As Double = Diameter + 2.0 * WallThickness
                            Dim rho_c_cc As Double = CoolantDensity
                            Dim mu_c_cc As Double = CoolantViscosity
                            Dim Cp_c_cc As Double = CoolantSpecificHeat
                            Dim k_c_cc As Double = CoolantThermalConductivity
                            Dim mFlow_c_cc As Double = CoolantMassFlowRate
                            If UseUtilityStream AndAlso Me.GraphicObject.InputConnectors.Count > 2 Then
                                Dim utilStr_cc = GetInletMaterialStream(2)
                                If utilStr_cc IsNot Nothing Then
                                    rho_c_cc = utilStr_cc.GetPhase("Mixture").Properties.density.GetValueOrDefault
                                    mu_c_cc = utilStr_cc.GetPhase("Mixture").Properties.viscosity.GetValueOrDefault
                                    Cp_c_cc = utilStr_cc.GetPhase("Mixture").Properties.heatCapacityCp.GetValueOrDefault * 1000
                                    k_c_cc = utilStr_cc.GetPhase("Mixture").Properties.thermalConductivity.GetValueOrDefault
                                    mFlow_c_cc = utilStr_cc.GetMassFlow()
                                End If
                            End If
                            CalculatedExternalHTC = AnnularJacketHTC(D_outer_cc, JacketDiameter, rho_c_cc, mu_c_cc, Cp_c_cc, k_c_cc, mFlow_c_cc)
                        End If
                        Dim U_eff_cc As Double = If(UseWallProperties, ComputeEffectiveHTC(T_react), OverallHeatTransferCoefficient)
                        Dim Q_step As Double = U_eff_cc * dA * (newCoolantProfile(step_idx + 1) - T_react)
                        If mCp > 0 Then
                            newCoolantProfile(step_idx) = newCoolantProfile(step_idx + 1) + Q_step / mCp
                        Else
                            newCoolantProfile(step_idx) = newCoolantProfile(step_idx + 1)
                        End If
                    Next

                    ' Check convergence: compare old and new coolant profiles
                    Dim maxDiff As Double = 0.0
                    For step_idx = 0 To nloopsCC
                        Dim diff = Math.Abs(newCoolantProfile(step_idx) - _coolantTempProfile(step_idx))
                        If diff > maxDiff Then maxDiff = diff
                    Next

                    _counterCurrentIter += 1

                    If maxDiff < _counterCurrentTolerance OrElse _counterCurrentIter >= _maxCounterCurrentIter Then
                        _counterCurrentConverged = True
                        _coolantTempProfile = newCoolantProfile
                        CoolantOutletTemperature = _coolantTempProfile(0) ' coolant exits at reactor inlet end
                    Else
                        ' Update coolant profile with relaxation and re-run
                        Dim relaxation As Double = 0.5
                        For step_idx = 0 To nloopsCC
                            _coolantTempProfile(step_idx) = (1 - relaxation) * _coolantTempProfile(step_idx) + relaxation * newCoolantProfile(step_idx)
                        Next
                        ' Reset reactor state for next iteration
                        ims = DirectCast(_savedImsState.CloneXML(), MaterialStream)
                        ims.SetPropertyPackage(PropertyPackage)
                        ims.SetFlowsheet(Me.FlowSheet)
                        PropertyPackage.CurrentMaterialStream = ims
                        currvol = 0.0
                        prevvol = 0.0
                        counter = 0
                        deltaV = deltaV0
                        _totalHeatExchanged = 0.0
                        DHr = 0.0
                        Hr0 = ims.Phases(0).Properties.enthalpy.GetValueOrDefault * W
                        T0 = ims.Phases(0).Properties.temperature.GetValueOrDefault
                        P0 = ims.Phases(0).Properties.pressure.GetValueOrDefault
                        DHRT.Clear()
                        Profile = New List(Of Tuple(Of Double, Double, Double, List(Of ProfileItem)))
                    End If
                Else
                    _counterCurrentConverged = True
                End If

            Loop Until _counterCurrentConverged OrElse ReactorOperationMode <> OperationMode.HeatExchange

            If Not dynamics Then

                If ReactorOperationMode = OperationMode.OutletTemperature Then

                    ims.Phases(0).Properties.temperature -= DeltaT * deltaV
                    IObj?.SetCurrent()
                    ims.PropertyPackage.CurrentMaterialStream = ims
                    ims.Calculate(True, True)

                End If

                Me.DeltaP = P0 - P

                RxiT.Clear()
                DHRi.Clear()
                DHr = 0.0#

                Dim feed = GetInletMaterialStream(0)

                For Each ar In Me.ReactionsSequence

                    i = 0
                    Do

                        'process reaction i

                        rxn = FlowSheet.Reactions(ar(i))

                        'reactions with the same base compound

                        Dim rset = FlowSheet.Reactions.Values.Where(Function(x) x.BaseReactant = rxn.BaseReactant).Select(Function(x2) x2.ID).ToList

                        Dim totalrxi = Rxi.Where(Function(x) rset.Contains(x.Key)).Select(Function(x2) x2.Value).ToArray.AbsSumY

                        Dim f = Abs(Rxi(rxn.ID)) / totalrxi
                        If Double.IsNaN(f) Or Double.IsInfinity(f) Then f = 1.0#

                        'extent in mol/s (SI molar flow), heat in kW = kJ/kmol of base compound * mol/s of base compound / 1000
                        RxiT.Add(rxn.ID, (ims.GetPhase("Mixture").Compounds(rxn.BaseReactant).MolarFlow.GetValueOrDefault() -
                                 feed.GetPhase("Mixture").Compounds(rxn.BaseReactant).MolarFlow.GetValueOrDefault()) /
                                 rxn.Components(rxn.BaseReactant).StoichCoeff * f)
                        DHRi.Add(rxn.ID, rxn.ReactionHeat * RxiT(rxn.ID) * Abs(rxn.Components(rxn.BaseReactant).StoichCoeff) / 1000)

                        i += 1

                    Loop Until i = ar.Count

                Next

                'overall reaction heat

                Dim DHrT As Double = 0

                For Each sb As Compound In ims.Phases(0).Compounds.Values
                    If N0.ContainsKey(sb.Name) Then
                        DHrT += sb.ConstantProperties.IG_Enthalpy_of_Formation_25C * sb.ConstantProperties.Molar_Weight * (N(sb.Name) - N00(sb.Name)) / 1000
                    End If
                Next

                If Me.ReactorOperationMode = OperationMode.Isothermic Then

                    'Products Enthalpy (kJ/kg * kg/s = kW)
                    Hp = ims.Phases(0).Properties.enthalpy.GetValueOrDefault * ims.Phases(0).Properties.massflow.GetValueOrDefault

                    Me.DeltaQ = DHrT + Hp - Hr0

                    Me.DeltaT = 0.0#

                    OutletTemperature = T0

                ElseIf Me.ReactorOperationMode = OperationMode.NonIsothermalNonAdiabatic Then

                    Me.DeltaQ = GetInletEnergyStream(1).EnergyFlow.GetValueOrDefault()

                    OutletTemperature = ims.GetTemperature()

                    Me.DeltaT = OutletTemperature - T0

                ElseIf Me.ReactorOperationMode = OperationMode.OutletTemperature Then

                    'Products Enthalpy (kJ/kg * kg/s = kW)
                    Hp = ims.Phases(0).Properties.enthalpy.GetValueOrDefault * ims.Phases(0).Properties.massflow.GetValueOrDefault

                    'Heat (kW)
                    Me.DeltaQ = DHrT + Hp - Hr0

                    Me.DeltaT = OutletTemperature - T0

                ElseIf Me.ReactorOperationMode = OperationMode.HeatExchange Then

                    Me.DeltaQ = _totalHeatExchanged

                    OutletTemperature = ims.GetTemperature()

                    Me.DeltaT = OutletTemperature - T0

                    ' Set coolant outlet temperature
                    If HeatExchangeCoolantFlowDirection = HeatExchangeCoolantMode.ConstantTemperature Then
                        CoolantOutletTemperature = CoolantInletTemperature
                    ElseIf HeatExchangeCoolantFlowDirection = HeatExchangeCoolantMode.CoCurrent Then
                        Dim nloopsCO As Integer = CInt(1.0 / deltaV)
                        CoolantOutletTemperature = _coolantTempProfile(nloopsCO)
                    End If
                    ' Counter-current outlet is already set during convergence loop

                    ' Update utility stream outlet if connected
                    If UseUtilityStream AndAlso Me.GraphicObject.OutputConnectors.Count > 1 AndAlso Me.GraphicObject.InputConnectors.Count > 2 Then
                        Dim utilOutCp = Me.GraphicObject.OutputConnectors(1)
                        If utilOutCp IsNot Nothing AndAlso utilOutCp.IsAttached Then
                            Dim utilOut As MaterialStream = FlowSheet.SimulationObjects(utilOutCp.AttachedConnector.AttachedTo.Name)
                            Dim utilIn = GetInletMaterialStream(2)
                            If utilIn IsNot Nothing AndAlso utilOut IsNot Nothing Then
                                utilOut.Assign(utilIn)
                                utilOut.Phases(0).Properties.temperature = CoolantOutletTemperature
                                utilOut.SpecType = StreamSpec.Temperature_and_Pressure
                                utilOut.Calculate(True, True)
                            End If
                        End If
                    End If

                Else

                    OutletTemperature = T

                    Me.DeltaT = OutletTemperature - T0

                End If

                ' comp. conversions
                For Each sb As Compound In ims.Phases(0).Compounds.Values
                    If Me.ComponentConversions.ContainsKey(sb.Name) AndAlso
                        feed.GetPhase("Mixture").Compounds(sb.Name).MolarFlow.GetValueOrDefault() > 0.0000000001 Then
                        Me.ComponentConversions(sb.Name) = Abs(feed.GetPhase("Mixture").Compounds(sb.Name).MolarFlow.GetValueOrDefault() -
                                                               ims.GetPhase("Mixture").Compounds(sb.Name).MolarFlow.GetValueOrDefault()) /
                                                               feed.GetPhase("Mixture").Compounds(sb.Name).MolarFlow.GetValueOrDefault()
                    End If
                Next

                Dim ms As MaterialStream
                Dim cp As IConnectionPoint
                Dim mtotal, wtotal As Double

                cp = Me.GraphicObject.OutputConnectors(0)
                If cp.IsAttached Then
                    ms = FlowSheet.SimulationObjects(cp.AttachedConnector.AttachedTo.Name)
                    With ms
                        .DefinedFlow = FlowSpec.Mass
                        .SpecType = ims.SpecType
                        .Phases(0).Properties.massflow = ims.Phases(0).Properties.massflow.GetValueOrDefault
                        .Phases(0).Properties.massfraction = 1
                        .Phases(0).Properties.temperature = ims.Phases(0).Properties.temperature.GetValueOrDefault
                        .Phases(0).Properties.pressure = ims.Phases(0).Properties.pressure.GetValueOrDefault
                        .Phases(0).Properties.enthalpy = ims.Phases(0).Properties.enthalpy.GetValueOrDefault
                        Dim comp As BaseClasses.Compound
                        mtotal = 0
                        wtotal = 0
                        For Each comp In .Phases(0).Compounds.Values
                            mtotal += ims.Phases(0).Compounds(comp.Name).MoleFraction.GetValueOrDefault
                            wtotal += ims.Phases(0).Compounds(comp.Name).MassFraction.GetValueOrDefault
                        Next
                        For Each comp In .Phases(0).Compounds.Values
                            comp.MoleFraction = ims.Phases(0).Compounds(comp.Name).MoleFraction.GetValueOrDefault / mtotal
                            comp.MassFraction = ims.Phases(0).Compounds(comp.Name).MassFraction.GetValueOrDefault / wtotal
                            comp.MassFlow = comp.MassFraction.GetValueOrDefault * .Phases(0).Properties.massflow.GetValueOrDefault
                            comp.MolarFlow = comp.MoleFraction.GetValueOrDefault * .Phases(0).Properties.molarflow.GetValueOrDefault
                        Next
                    End With
                End If

                If ReactorOperationMode <> OperationMode.NonIsothermalNonAdiabatic Then
                    'energy stream - update energy flow value (kW)
                    Dim estr = GetInletEnergyStream(1)
                    If estr IsNot Nothing Then
                        With estr
                            .EnergyFlow = DeltaQ.GetValueOrDefault
                            .GraphicObject.Calculated = True
                        End With
                    End If
                End If

            End If

            IObj?.Close()

            Return negative

        End Function

        ''' <summary>Clears the calculated results from the outlet material streams.</summary>
        Public Overrides Sub DeCalculate()

            Dim j As Integer = 0

            Dim ms As MaterialStream
            Dim cp As IConnectionPoint

            cp = Me.GraphicObject.OutputConnectors(0)
            If cp.IsAttached Then
                ms = FlowSheet.SimulationObjects(cp.AttachedConnector.AttachedTo.Name)
                With ms
                    .Phases(0).Properties.temperature = Nothing
                    .Phases(0).Properties.pressure = Nothing
                    .Phases(0).Properties.enthalpy = Nothing
                    Dim comp As BaseClasses.Compound
                    j = 0
                    For Each comp In .Phases(0).Compounds.Values
                        comp.MoleFraction = 0
                        comp.MassFraction = 0
                        j += 1
                    Next
                    .Phases(0).Properties.massflow = Nothing
                    .Phases(0).Properties.massfraction = 1
                    .Phases(0).Properties.molarfraction = 1
                    .GraphicObject.Calculated = False
                End With
            End If

        End Sub

        ''' <summary>Returns the value of the specified property, converted to the given unit system.</summary>
        Public Overrides Function GetPropertyValue(ByVal prop As String, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As Object

            Dim val0 As Object = MyBase.GetPropertyValue(prop, su)

            If Not val0 Is Nothing Then
                Return val0
            Else
                If su Is Nothing Then su = New SystemsOfUnits.SI
                Dim cv As New SystemsOfUnits.Converter
                Dim value As Double = 0

                If prop.Contains("_") And Not prop.Contains(":") Then

                    Dim propidx As Integer = Convert.ToInt32(prop.Split("_")(2))

                    Select Case propidx
                        Case 0
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.deltaP, Me.DeltaP.GetValueOrDefault)
                        Case 1
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.time, Me.ResidenceTime)
                        Case 2
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.volume, Me.Volume)
                        Case 3
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.distance, Me.Length)
                        Case 4
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.density, Me.CatalystLoading)
                        Case 5
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.diameter, Me.CatalystParticleDiameter)
                        Case 6
                            value = CatalystVoidFraction
                        Case 7
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.deltaT, Me.DeltaT.GetValueOrDefault)
                        Case 8
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ.GetValueOrDefault)
                        Case 9
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.diameter, Me.Diameter)
                        Case 10
                            value = NumberOfTubes
                        Case 11
                            value = dV
                        Case 12
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.temperature, OutletTemperature)
                        Case 13
                            value = OverallHeatTransferCoefficient
                        Case 14
                            value = HeatExchangeArea
                        Case 15
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.temperature, CoolantInletTemperature)
                        Case 16
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.massflow, CoolantMassFlowRate)
                        Case 17
                            value = CoolantSpecificHeat
                        Case 18
                            value = CInt(HeatExchangeCoolantFlowDirection)
                        Case 19
                            value = CInt(HeatExchangeAreaCalculationMode)
                        Case 20
                            value = If(UseUtilityStream, 1, 0)
                        Case 21
                            value = WallThickness
                        Case 22
                            value = InternalHTC
                        Case 23
                            value = ExternalHTC
                        Case 24
                            value = If(UseWallProperties, 1, 0)
                        Case 25
                            value = CalculatedOverallHTC
                        Case 26
                            value = If(CalculateInternalHTC, 1, 0)
                        Case 27
                            value = If(CalculateExternalHTC, 1, 0)
                        Case 28
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.diameter, JacketDiameter)
                        Case 29
                            value = CoolantDensity
                        Case 30
                            value = CoolantViscosity
                        Case 31
                            value = CoolantThermalConductivity
                        Case 32
                            value = CalculatedInternalHTC
                        Case 33
                            value = CalculatedExternalHTC
                    End Select

                Else

                    Select Case prop
                        Case "Calculation Mode"
                            Select Case ReactorOperationMode
                                Case OperationMode.Adiabatic
                                    Return "Adiabatic"
                                Case OperationMode.Isothermic
                                    Return "Isothermic"
                                Case OperationMode.OutletTemperature
                                    Return "Defined Temperature"
                                Case OperationMode.HeatExchange
                                    Return "Heat Exchange"
                            End Select
                        Case Else
                            If prop.Contains("Conversion") Then
                                Dim comp = prop.Split(": ")(0)
                                If ComponentConversions.ContainsKey(comp) Then
                                    value = ComponentConversions(comp) * 100
                                Else
                                    value = 0.0
                                End If
                            End If
                            If prop.Contains("Extent") Then
                                Dim rx = prop.Split(": ")(0)
                                Dim rx2 = FlowSheet.Reactions.Values.Where(Function(x) x.Name = rx).FirstOrDefault
                                If rx2 IsNot Nothing AndAlso Rxi.ContainsKey(rx2.ID) Then
                                    value = SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, RxiT(rx2.ID))
                                Else
                                    value = 0.0
                                End If
                            End If
                            If prop.Contains("Rate") Then
                                Dim rx = prop.Split(": ")(0)
                                Dim rx2 = FlowSheet.Reactions.Values.Where(Function(x) x.Name = rx).FirstOrDefault
                                If rx2 IsNot Nothing AndAlso Rxi.ContainsKey(rx2.ID) Then
                                    value = SystemsOfUnits.Converter.ConvertFromSI(su.reac_rate, RxiT(rx2.ID) / Volume)
                                Else
                                    value = 0.0
                                End If
                            End If
                            If prop.Contains("Heat") Then
                                Dim rx = prop.Split(": ")(0)
                                Dim rx2 = FlowSheet.Reactions.Values.Where(Function(x) x.Name = rx).FirstOrDefault
                                If rx2 IsNot Nothing AndAlso DHRi.ContainsKey(rx2.ID) Then
                                    value = SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, DHRi(rx2.ID))
                                Else
                                    value = 0.0
                                End If
                            End If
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
                Case PropertyType.RW
                    For i = 0 To 34
                        proplist.Add("PROP_PF_" + CStr(i))
                    Next
                Case PropertyType.WR
                    For i = 0 To 34
                        proplist.Add("PROP_PF_" + CStr(i))
                    Next
                Case PropertyType.ALL, PropertyType.RO
                    For i = 0 To 34
                        proplist.Add("PROP_PF_" + CStr(i))
                    Next
                    proplist.Add("Calculation Mode")
                    For Each item In ComponentConversions
                        proplist.Add(item.Key + ": Conversion")
                    Next
                    For Each dbl As KeyValuePair(Of String, Double) In RxiT
                        proplist.Add(FlowSheet.Reactions(dbl.Key).Name + ": Reaction Extent")
                    Next
                    For Each dbl As KeyValuePair(Of String, Double) In RxiT
                        proplist.Add(FlowSheet.Reactions(dbl.Key).Name + ": Reaction Rate")
                    Next
                    For Each dbl As KeyValuePair(Of String, Double) In DHRi
                        proplist.Add(FlowSheet.Reactions(dbl.Key).Name + ": Reaction Heat")
                    Next
            End Select
            Return proplist.ToArray(GetType(System.String))
            proplist = Nothing
        End Function

        ''' <summary>Sets the value of the specified property from the given value and unit system.</summary>
        Public Overrides Function SetPropertyValue(ByVal prop As String, ByVal propval As Object, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As Boolean

            If MyBase.SetPropertyValue(prop, propval, su) Then Return True
            If Not prop.StartsWith("PROP_") Then Return SetNamedPropertyValue(prop, propval)

            If su Is Nothing Then su = New SystemsOfUnits.SI
            Dim cv As New SystemsOfUnits.Converter
            Dim propidx As Integer = Convert.ToInt32(prop.Split("_")(2))

            Select Case propidx
                Case 0
                    Me.DeltaP = SystemsOfUnits.Converter.ConvertToSI(su.deltaP, propval)
                Case 1
                    Me.ResidenceTime = SystemsOfUnits.Converter.ConvertToSI(su.time, propval)
                Case 2
                    Me.Volume = SystemsOfUnits.Converter.ConvertToSI(su.volume, propval)
                Case 3
                    Me.Length = SystemsOfUnits.Converter.ConvertToSI(su.distance, propval)
                Case 4
                    Me.CatalystLoading = SystemsOfUnits.Converter.ConvertToSI(su.density, propval)
                Case 5
                    Me.CatalystParticleDiameter = SystemsOfUnits.Converter.ConvertToSI(su.diameter, propval)
                Case 6
                    CatalystVoidFraction = propval
                Case 7
                    Me.DeltaT = SystemsOfUnits.Converter.ConvertToSI(su.deltaT, propval)
                Case 9
                    Me.Diameter = SystemsOfUnits.Converter.ConvertToSI(su.diameter, propval)
                Case 10
                    NumberOfTubes = propval
                Case 11
                    dV = propval
                Case 12
                    OutletTemperature = SystemsOfUnits.Converter.ConvertToSI(su.temperature, propval)
                Case 13
                    OverallHeatTransferCoefficient = propval
                Case 14
                    HeatExchangeArea = propval
                Case 15
                    CoolantInletTemperature = SystemsOfUnits.Converter.ConvertToSI(su.temperature, propval)
                Case 16
                    CoolantMassFlowRate = SystemsOfUnits.Converter.ConvertToSI(su.massflow, propval)
                Case 17
                    CoolantSpecificHeat = propval
                Case 18
                    HeatExchangeCoolantFlowDirection = CType(Convert.ToInt32(propval), Reactors.HeatExchangeCoolantMode)
                Case 19
                    HeatExchangeAreaCalculationMode = CType(Convert.ToInt32(propval), Reactors.HeatExchangeAreaMode)
                Case 20
                    UseUtilityStream = Convert.ToBoolean(propval)
                Case 21
                    WallThickness = propval
                Case 22
                    InternalHTC = propval
                Case 23
                    ExternalHTC = propval
                Case 24
                    UseWallProperties = Convert.ToBoolean(propval)
                Case 26
                    CalculateInternalHTC = Convert.ToBoolean(propval)
                Case 27
                    CalculateExternalHTC = Convert.ToBoolean(propval)
                Case 28
                    JacketDiameter = SystemsOfUnits.Converter.ConvertToSI(su.diameter, propval)
                Case 29
                    CoolantDensity = propval
                Case 30
                    CoolantViscosity = propval
                Case 31
                    CoolantThermalConductivity = propval
                Case 34
                    CatalystParticleSphericity = propval
            End Select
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

                If prop.Contains("_") And Not prop.Contains(":") Then

                    Try

                        Dim propidx As Integer = Convert.ToInt32(prop.Split("_")(2))

                        Select Case propidx
                            Case 0
                                value = su.deltaP
                            Case 1
                                value = su.time
                            Case 2
                                value = su.volume
                            Case 3
                                value = su.distance
                            Case 4
                                value = su.density
                            Case 5
                                value = su.diameter
                            Case 6
                                value = ""
                            Case 7
                                value = su.deltaT
                            Case 8
                                value = su.heatflow
                            Case 9
                                value = su.diameter
                            Case 10, 11
                                value = ""
                            Case 12
                                value = su.temperature
                            Case 13
                                value = "W/m2.K"
                            Case 14
                                value = "m2"
                            Case 15
                                value = su.temperature
                            Case 16
                                value = su.massflow
                            Case 17
                                value = "J/kg.K"
                            Case 18, 19, 20, 24
                                value = ""
                            Case 21
                                value = "m"
                            Case 22, 23, 25, 32, 33
                                value = "W/m2.K"
                            Case 26, 27
                                value = ""
                            Case 28
                                value = su.diameter
                            Case 29
                                value = su.density
                            Case 30
                                value = "Pa.s"
                            Case 31
                                value = "W/m.K"
                        End Select

                    Catch ex As Exception

                        Return ""

                    End Try

                Else

                    Select Case prop
                        Case "Calculation Mode"
                            Return ""
                        Case Else
                            If prop.Contains("Conversion") Then value = "%"
                            If prop.Contains("Rate") Then value = su.reac_rate
                            If prop.Contains("Extent") Then value = su.molarflow
                            If prop.Contains("Heat") Then value = su.heatflow
                    End Select

                End If

                Return value

            End If

        End Function

        ''' <summary>Returns the icon bitmap as a byte array.</summary>
        Public Overrides Function GetIconBitmapBytes() As Byte()

            Return GetBytesFromResource("DWSIM.UnitOperations.pfr.png")

        End Function

        ''' <summary>Returns the localised display description for this reactor.</summary>
        Public Overrides Function GetDisplayDescription() As String
            Return ResMan.GetLocalString("PFR_Desc")
        End Function

        ''' <summary>Returns the localised display name for this reactor.</summary>
        Public Overrides Function GetDisplayName() As String
            Return ResMan.GetLocalString("PFR_Name")
        End Function

        ''' <summary>Gets a value indicating whether this reactor is compatible with mobile/cross-platform interfaces.</summary>
        Public Overrides ReadOnly Property MobileCompatible As Boolean
            Get
                Return True
            End Get
        End Property

        ''' <summary>Generates a plain-text report of the reactor results using the specified units and format.</summary>
        Public Overrides Function GetReport(su As IUnitsOfMeasure, ci As Globalization.CultureInfo, numberformat As String) As String

            Dim str As New Text.StringBuilder

            str.AppendLine("Reactor: " & Me.GraphicObject.Tag)
            str.AppendLine(L10n.T("Property Package: {0}", Me.PropertyPackage.ComponentName))
            str.AppendLine()
            str.AppendLine(L10n.T("Calculation Parameters"))
            str.AppendLine()
            str.AppendLine(("    " & L10n.T("Calculation Mode: {0}", ReactorOperationMode.ToString)))
            str.AppendLine(("    " & L10n.T("Reactor Volume: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.volume, Me.Volume).ToString(numberformat, ci), su.volume)))
            str.AppendLine(("    " & L10n.T("Reactor Length: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.distance, Me.Length).ToString(numberformat, ci), su.distance)))
            str.AppendLine(("    " & L10n.T("Pressure Drop: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.DeltaP.GetValueOrDefault).ToString(numberformat, ci), su.deltaP)))
            str.AppendLine()
            str.AppendLine("Results")
            str.AppendLine()
            Select Case Me.ReactorOperationMode
                Case OperationMode.Adiabatic
                    str.AppendLine(("    " & L10n.T("Outlet Temperature: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.temperature, Me.OutletTemperature).ToString(numberformat, ci), su.temperature)))
                Case OperationMode.Isothermic
                    str.AppendLine(("    " & L10n.T("Heat Added/Removed: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ.GetValueOrDefault).ToString(numberformat, ci), su.heatflow)))
                Case OperationMode.OutletTemperature
                    str.AppendLine(("    " & L10n.T("Outlet Temperature: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.temperature, Me.OutletTemperature).ToString(numberformat, ci), su.temperature)))
                    str.AppendLine(("    " & L10n.T("Heat Added/Removed: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ.GetValueOrDefault).ToString(numberformat, ci), su.heatflow)))
                Case OperationMode.HeatExchange
                    str.AppendLine(("    " & L10n.T("Outlet Temperature: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.temperature, Me.OutletTemperature).ToString(numberformat, ci), su.temperature)))
                    str.AppendLine(("    " & L10n.T("Heat Exchanged: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ.GetValueOrDefault).ToString(numberformat, ci), su.heatflow)))
                    str.AppendLine(("    " & L10n.T("Coolant Outlet Temperature: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.temperature, Me.CoolantOutletTemperature).ToString(numberformat, ci), su.temperature)))
                    str.AppendLine(("    " & L10n.T("Heat Transfer Area: {0} m2", Me.CalculatedHeatExchangeArea.ToString(numberformat, ci))))
                    If Me.UseWallProperties Then
                        str.AppendLine(("    " & L10n.T("Wall Material: {0}", Me.WallMaterial)))
                        str.AppendLine(("    " & L10n.T("Wall Thickness: {0} m", Me.WallThickness.ToString(numberformat, ci))))
                        str.AppendLine(("    " & L10n.T("Internal HTC: {0} W/m2.K", Me.InternalHTC.ToString(numberformat, ci))))
                        str.AppendLine(("    " & L10n.T("External HTC: {0} W/m2.K", Me.ExternalHTC.ToString(numberformat, ci))))
                        str.AppendLine(("    " & L10n.T("Calculated Overall HTC: {0} W/m2.K", Me.CalculatedOverallHTC.ToString(numberformat, ci))))
                    End If
            End Select
            str.AppendLine(("    " & L10n.T("Residence Time: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.time, Me.ResidenceTime).ToString(numberformat, ci), su.time)))
            str.AppendLine()
            str.AppendLine(L10n.T("Reaction Extents"))
            str.AppendLine()
            For Each dbl As KeyValuePair(Of String, Double) In Me.RxiT
                str.AppendLine("    " & Me.GetFlowsheet.Reactions(dbl.Key).Name & ": " & SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, dbl.Value).ToString(numberformat, ci) & " " & su.molarflow)
            Next
            str.AppendLine()
            str.AppendLine(L10n.T("Reaction Rates"))
            str.AppendLine()
            For Each dbl As KeyValuePair(Of String, Double) In Me.RxiT
                str.AppendLine("    " & Me.GetFlowsheet.Reactions(dbl.Key).Name & ": " & SystemsOfUnits.Converter.ConvertFromSI(su.reac_rate, (dbl.Value / Me.Volume)).ToString(numberformat, ci) & " " & su.reac_rate)
            Next
            str.AppendLine()
            str.AppendLine(L10n.T("Reaction Heats"))
            str.AppendLine()
            For Each dbl As KeyValuePair(Of String, Double) In Me.DHRi
                str.AppendLine("    " & Me.GetFlowsheet.Reactions(dbl.Key).Name & ": " & SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, dbl.Value).ToString(numberformat, ci) & " " & su.heatflow)
            Next
            str.AppendLine()
            str.AppendLine(L10n.T("Compound Conversions"))
            str.AppendLine()
            For Each dbl As KeyValuePair(Of String, Double) In Me.ComponentConversions
                If dbl.Value > 0 Then
                    str.AppendLine("    " & dbl.Key & ": " & (dbl.Value * 100).ToString(numberformat, ci) & "%")
                End If
            Next
            Return str.ToString

        End Function

        ''' <summary>Generates a structured report of the reactor results as a list of typed tuples.</summary>
        Public Overrides Function GetStructuredReport() As List(Of Tuple(Of ReportItemType, String()))

            Dim su As IUnitsOfMeasure = GetFlowsheet().FlowsheetOptions.SelectedUnitSystem
            Dim nf = GetFlowsheet().FlowsheetOptions.NumberFormat

            Dim list As New List(Of Tuple(Of ReportItemType, String()))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {L10n.T("Results Report for Plug Flow Reactor '{0}'", Me.GraphicObject.Tag)}))
            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.SingleColumn, New String() {L10n.T("Calculated successfully on {0}", LastUpdated.ToString)}))


            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {L10n.T("Calculation Parameters")}))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.DoubleColumn, New String() {L10n.T("Calculation Mode"), ReactorOperationMode.ToString}))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {"Results"}))

            Select Case Me.ReactorOperationMode
                Case OperationMode.Adiabatic
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Temperature"),
                            Me.OutletTemperature.ConvertFromSI(su.temperature).ToString(nf), su.temperature}))
                Case OperationMode.Isothermic
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Heat Added/Removed"),
                            Me.DeltaQ.GetValueOrDefault.ConvertFromSI(su.heatflow).ToString(nf), su.heatflow}))
                Case OperationMode.OutletTemperature
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Temperature"),
                            Me.OutletTemperature.ConvertFromSI(su.temperature).ToString(nf), su.temperature}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Heat Added/Removed"),
                            Me.DeltaQ.GetValueOrDefault.ConvertFromSI(su.heatflow).ToString(nf), su.heatflow}))
                Case OperationMode.HeatExchange
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Temperature"),
                            Me.OutletTemperature.ConvertFromSI(su.temperature).ToString(nf), su.temperature}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Heat Exchanged"),
                            Me.DeltaQ.GetValueOrDefault.ConvertFromSI(su.heatflow).ToString(nf), su.heatflow}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Coolant Outlet Temperature"),
                            Me.CoolantOutletTemperature.ConvertFromSI(su.temperature).ToString(nf), su.temperature}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Heat Transfer Area"),
                            Me.CalculatedHeatExchangeArea.ToString(nf), "m2"}))
                    If Me.UseWallProperties Then
                        list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                                New String() {L10n.T("Calculated Overall HTC"),
                                Me.CalculatedOverallHTC.ToString(nf), "W/m2.K"}))
                    End If
            End Select

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn, New String() {L10n.T("Pressure Drop"), SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.DeltaP.GetValueOrDefault).ToString(nf), su.deltaP}))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                    New String() {L10n.T("Residence Time"),
                    ResidenceTime.ConvertFromSI(su.time).ToString(nf),
                    su.time}))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {L10n.T("Reaction Extents")}))
            If Not Me.Conversions Is Nothing Then
                For Each dbl As KeyValuePair(Of String, Double) In Me.RxiT
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {Me.GetFlowsheet.Reactions(dbl.Key).Name,
                            (dbl.Value).ConvertFromSI(su.molarflow).ToString(nf), su.molarflow}))
                Next
            End If

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {L10n.T("Reaction Rates")}))
            If Not Me.Conversions Is Nothing Then
                For Each dbl As KeyValuePair(Of String, Double) In Me.RxiT
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {Me.GetFlowsheet.Reactions(dbl.Key).Name,
                            (dbl.Value / Volume).ConvertFromSI(su.reac_rate).ToString(nf), su.reac_rate}))
                Next
            End If

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {L10n.T("Reaction Heats")}))
            If Not Me.Conversions Is Nothing Then
                For Each dbl As KeyValuePair(Of String, Double) In Me.DHRi
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {Me.GetFlowsheet.Reactions(dbl.Key).Name,
                            (dbl.Value).ConvertFromSI(su.heatflow).ToString(nf), su.heatflow}))
                Next
            End If

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {L10n.T("Compound Conversions")}))
            For Each dbl As KeyValuePair(Of String, Double) In Me.ComponentConversions
                If dbl.Value >= 0 Then list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {dbl.Key,
                            (dbl.Value * 100).ToString(nf), "%"}))
            Next

            Return list

        End Function
        ''' <summary>Returns a human-readable description of the specified property.</summary>
        Public Overrides Function GetPropertyDescription(p As String) As String
            If p.Equals("Calculation Mode") Then
                Return L10n.T("Select the calculation mode of this reactor.")
            ElseIf p.Equals("Pressure Drop") Then
                Return L10n.T("Enter the desired pressure drop for this reactor.")
            ElseIf p.Equals("Outlet Temperature") Then
                Return L10n.T("If you chose 'Outlet Temperature' as the calculation mode, enter the desired value. If you chose a different calculation mode, this parameter will be calculated.")
            ElseIf p.Equals("Reactor Volume") Then
                Return L10n.T("Define the active volume of this reactor.")
            ElseIf p.Equals("Reactor Length") Then
                Return L10n.T("Define the active length of this reactor.")
            ElseIf p.Equals("Catalyst Loading") Then
                Return L10n.T("Enter the amount of catalyst per unit volume (for HetCat reactions only).")
            ElseIf p.Equals("Catalyst Diameter") Then
                Return L10n.T("Enter the diameter of the catalyst sphere (for HetCat reactions only).")
            ElseIf p.Equals("Catalyst Void Fraction") Then
                Return L10n.T("Enter the void fraction of the catalyst bed in the reactor (for HetCat reactions only).")
            Else
                Return p
            End If
        End Function

        ''' <summary>Returns an OxyPlot chart model for the specified profile chart name.</summary>
        Public Overrides Function GetChartModel(name As String) As Object

            If points Is Nothing Then Return Nothing

            If points.Count = 0 Then Return Nothing

            Dim su = FlowSheet.FlowsheetOptions.SelectedUnitSystem

            Dim model = New PlotModel() With {.Subtitle = name, .Title = GraphicObject.Tag}

            model.TitleFontSize = 11
            model.SubtitleFontSize = 10

            model.Axes.Add(New LinearAxis() With {
                .MajorGridlineStyle = LineStyle.Dash,
                .MinorGridlineStyle = LineStyle.Dot,
                .Position = AxisPosition.Bottom,
                .FontSize = 10,
                .Title = "Length (" + su.distance + ")"
            })

            model.LegendFontSize = 9
            model.LegendPlacement = LegendPlacement.Outside
            model.LegendOrientation = LegendOrientation.Horizontal
            model.LegendPosition = LegendPosition.BottomCenter
            model.TitleHorizontalAlignment = TitleHorizontalAlignment.CenteredWithinView

            Dim vx As New List(Of Double)(), vy As New List(Of Double)()
            Dim vya As New List(Of List(Of Double))()
            Dim vn As New List(Of String)()

            For Each obj In points
                vx.Add(DirectCast(obj, Double())(0))
            Next

            Dim j As Integer
            For j = 1 To ComponentConversions.Count + 2
                vy = New List(Of Double)()
                For Each obj In points
                    vy.Add(DirectCast(obj, Double())(j))
                Next
                vya.Add(vy)
            Next
            For Each st In ComponentConversions.Keys
                vn.Add(st)
            Next
            Dim color As OxyColor

            Select Case name

                Case "Temperature Profile"

                    model.Axes.Add(New LinearAxis() With {
                        .MajorGridlineStyle = LineStyle.Dash,
                        .MinorGridlineStyle = LineStyle.Dot,
                        .Position = AxisPosition.Left,
                        .FontSize = 10,
                        .Title = "Temperature (" + su.temperature + ")",
                        .Key = "temp"
                    })

                    color = OxyColors.Blue
                    model.AddLineSeries(SystemsOfUnits.Converter.ConvertArrayFromSI(su.distance, vx.ToArray()), SystemsOfUnits.Converter.ConvertArrayFromSI(su.temperature, vya(ComponentConversions.Count).ToArray()), color)
                    model.Series(model.Series.Count - 1).Title = "Temperature"
                    DirectCast(model.Series(model.Series.Count - 1), OxyPlot.Series.LineSeries).YAxisKey = "temp"

                Case "Pressure Profile"

                    model.Axes.Add(New LinearAxis() With {
                        .MajorGridlineStyle = LineStyle.Dash,
                        .MinorGridlineStyle = LineStyle.Dot,
                        .Position = AxisPosition.Left,
                        .FontSize = 10,
                        .Title = "Pressure (" + su.pressure + ")",
                        .Key = "press"
                    })

                    color = OxyColors.Green
                    model.AddLineSeries(SystemsOfUnits.Converter.ConvertArrayFromSI(su.distance, vx.ToArray()), SystemsOfUnits.Converter.ConvertArrayFromSI(su.pressure, vya(ComponentConversions.Count + 1).ToArray()), color)
                    model.Series(model.Series.Count - 1).Title = "Pressure"
                    DirectCast(model.Series(model.Series.Count - 1), OxyPlot.Series.LineSeries).YAxisKey = "press"

                Case "Concentration Profile"

                    model.Axes.Add(New LinearAxis() With {
                        .MajorGridlineStyle = LineStyle.Dash,
                        .MinorGridlineStyle = LineStyle.Dot,
                        .Position = AxisPosition.Left,
                        .FontSize = 10,
                        .Title = "Concentration (" + su.molar_conc + ")",
                        .Key = "conc"
                    })

                    For j = 0 To vn.Count - 1
                        Select Case j
                            Case 0
                                color = OxyColors.Red
                            Case 1
                                color = OxyColors.Blue
                            Case 2
                                color = OxyColors.Green
                            Case 3
                                color = OxyColors.Yellow
                            Case 4
                                color = OxyColors.Orange
                            Case 5
                                color = OxyColors.Salmon
                            Case 6
                                color = OxyColors.Brown
                            Case 7
                                color = OxyColors.Cyan
                            Case 8
                                color = OxyColors.Purple
                            Case Else
                                color = OxyColor.FromRgb(New Random(j).Next(0, 255), New Random(j + 100).Next(0, 255), New Random(j - 100).Next(0, 255))
                        End Select
                        model.AddLineSeries(SystemsOfUnits.Converter.ConvertArrayFromSI(su.distance, vx.ToArray()), SystemsOfUnits.Converter.ConvertArrayFromSI(su.molar_conc, vya(j).ToArray()), color)
                        model.Series(model.Series.Count - 1).Title = vn(j)
                        DirectCast(model.Series(model.Series.Count - 1), OxyPlot.Series.LineSeries).YAxisKey = "conc"
                    Next

            End Select

            Return model

        End Function

        ''' <summary>Returns the list of available profile chart names for this PFR.</summary>
        Public Overrides Function GetChartModelNames() As List(Of String)
            Return New List(Of String)({"Temperature Profile", "Pressure Profile", "Concentration Profile"})
        End Function

    End Class

End Namespace



