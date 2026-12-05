'    Equilibrium Reactor Calculation Routines 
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
Imports DWSIM.Interfaces.Enums
Imports DWSIM.SharedClasses
Imports DWSIM.Thermodynamics.Streams
Imports DWSIM.Thermodynamics
Imports DWSIM.MathOps.MathEx
Imports DWSIM.MathOps.MathEx.Common
Imports DotNumerics.Optimization
Imports DotNumerics.Scaling
Imports DWSIM.UnitOperations.Streams
Imports DWSIM.ExtensionMethods
Imports System.Globalization
Imports DWSIM.Localization

Namespace Reactors

    ''' <summary>
    ''' Represents an Equilibrium Reactor that determines product composition by minimising the
    ''' Gibbs free energy along reaction-extent coordinates for a set of equilibrium-type reactions.
    ''' Supports isothermal, adiabatic, and outlet-temperature operating modes.
    ''' </summary>
    <System.Serializable()> Public Partial Class Reactor_Equilibrium

        Inherits Reactor

        ''' <summary>Gets a value indicating whether this reactor supports dynamic simulation mode.</summary>
        Public Overrides ReadOnly Property SupportsDynamicMode As Boolean = True

        ''' <summary>Gets a value indicating whether this reactor exposes dedicated dynamic-mode properties.</summary>
        Public Overrides ReadOnly Property HasPropertiesForDynamicMode As Boolean = True


        ''' <summary>The classic (WinForms) editor window open for this reactor, if any. Not saved with the flowsheet.</summary>
        <NonSerialized> <Xml.Serialization.XmlIgnore> Public f As Object

        Dim tmpx As Double(), tmpdx As Double()

        Dim tms As MaterialStream

        Dim N0 As New Dictionary(Of String, Double)
        Dim N0RLX As New Dictionary(Of String, Double)
        Dim DN As New Dictionary(Of String, Double)
        Dim N As New Dictionary(Of String, Double)

        Dim T, T0, P, P0, Ninerts, Winerts, E(,), Hr0, Qin As Double

        Dim Tab As Double?

        Dim r, c, els, comps As Integer

        Private rv, rl As Integer

#Region "Properties"

        ''' <summary>Gets or sets the initial total Gibbs free energy of the system (kJ/mol) before reaction.</summary>
        Public Property InitialGibbsEnergy As Double = 0.0

        ''' <summary>Gets or sets the final total Gibbs free energy of the system (kJ/mol) after reaction.</summary>
        Public Property FinalGibbsEnergy As Double = 0.0

        ''' <summary>Gets or sets the dictionary of calculated reaction extents, keyed by reaction ID.</summary>
        Public Property ReactionExtents As New Dictionary(Of String, Double)

        ''' <summary>Gets or sets the dictionary of reaction extents from the previous iteration, used for warm-starting.</summary>
        Public Property PreviousReactionExtents As New Dictionary(Of String, Double)

        ''' <summary>Gets or sets the list of compound IDs participating in the equilibrium reactions.</summary>
        Public Property ComponentIDs As New List(Of String)

        ''' <summary>Gets or sets whether the solver uses the previous solution as a starting point.</summary>
        Public Property UsePreviousSolution As Boolean = False

        ''' <summary>Gets or sets the convergence tolerance for the inner (reaction-extent) optimisation loop.
        ''' A new reactor starts at 1e-7 (it was 1e-3, which left the outlet up to a few 1e-3 mole fraction away from
        ''' equilibrium at the same cost); a saved file keeps its own value.</summary>
        Public Property InternalLoopTolerance As Double = 0.0000001

        ''' <summary>Gets or sets the convergence tolerance for the outer (energy-balance) iteration loop.</summary>
        Public Property ExternalLoopTolerance As Double = 0.01

        ''' <summary>Gets or sets the maximum number of iterations for the inner optimisation loop.</summary>
        Public Property InternalLoopMaximumIterations As Integer = 1000

        ''' <summary>Gets or sets the maximum number of iterations for the outer energy-balance loop.</summary>
        Public Property ExternalLoopMaximumIterations As Integer = 50

        ''' <summary>Gets or sets whether the IPOPT solver is used for the optimisation (otherwise a simplex method is used).</summary>
        Public Property UseIPOPTSolver As Boolean = True

        Private LogErrorFunction As Boolean = False

        Private NoPenVal As Boolean = False

        Private MinVal, MaxVal As Double

        Private PenaltyValueScheme As Integer = 0

#End Region

#Region "Auxiliary Functions"

        ''' <summary>
        ''' Molar density of a phase at the given conditions, in mol/m3, taken from the
        ''' compressibility factor. Used by the concentration-based reaction bases.
        ''' </summary>
        ''' <returns>The molar density, or zero when the phase has no valid compressibility factor.</returns>
        Private Shared Function MolarDensity(pp As PropertyPackages.PropertyPackage, Vz As Double(),
                                             T As Double, P As Double, state As PhaseName) As Double

            Dim Z = pp.AUX_Z(Vz, T, P, state)

            If Double.IsNaN(Z) OrElse Z <= 0.0 Then Return 0.0

            Return P / (Z * 8.314 * T)

        End Function

        Private Function FunctionValueRLX(x As Double, ridx As Integer, IObj As InspectorItem) As Double

            If Double.IsNaN(x) Then Throw New Exception(L10n.T("Convergence Error"))

            Dim i, j As Integer

            Dim pp As PropertyPackages.PropertyPackage = Me.PropertyPackage

            i = 0
            For Each s As String In N.Keys
                DN(s) = 0
                DN(s) += E(i, ridx) * x
                i += 1
            Next

            For Each s As String In DN.Keys
                N(s) = N0RLX(s) + DN(s)
            Next

            Dim fw(c), fm(c), sumfm, sum1, sumn, sumw As Double

            N.Values.CopyTo(fm, 0)

            sumfm = Sum(fm) + Ninerts

            sum1 = 0.0#
            sumn = 0.0#
            For Each s As Compound In tms.Phases(0).Compounds.Values
                If Me.ComponentIDs.Contains(s.Name) Then
                    s.MolarFlow = N(s.Name)
                    s.MoleFraction = N(s.Name) / sumfm
                    sum1 += N(s.Name) * s.ConstantProperties.Molar_Weight / 1000
                Else
                    s.MoleFraction = s.MolarFlow / sumfm
                End If
                sumn += s.MolarFlow
            Next

            tms.Phases(0).Properties.molarflow = sumn

            sumw = 0.0#
            For Each s As Compound In tms.Phases(0).Compounds.Values
                If Me.ComponentIDs.Contains(s.Name) Then
                    s.MassFlow = N(s.Name) * s.ConstantProperties.Molar_Weight / 1000
                End If
                s.MassFraction = s.MassFlow / (sum1 + Winerts)
                sumw += s.MassFlow
            Next

            tms.Phases(0).Properties.massflow = sumw

            pp.CurrentMaterialStream = tms

            tms.SetTemperature(T)

            Dim cpv(tms.Phases(0).Compounds.Count - 1), cpl(tms.Phases(0).Compounds.Count - 1), basis(tms.Phases(0).Compounds.Count - 1) As Double
            Dim Vzg(tms.Phases(0).Compounds.Count - 1) As Double
            Dim f As Double

            Dim Vz As Double() = pp.RET_VMOL(PropertyPackages.Phase.Mixture)

            Dim fugv(tms.Phases(0).Compounds.Count - 1), fugl(tms.Phases(0).Compounds.Count - 1), prod As Double

            ' Molar density of each phase, computed on first use so the bases that do not need it
            ' do not pay for the extra compressibility factor.
            Dim rhomolv As Double = -1.0, rhomoll As Double = -1.0

            IObj?.SetCurrent()
            If rv > 0 Then fugv = pp.DW_CalcFugCoeff(Vz, T, P, PropertyPackages.State.Vapor)
            IObj?.SetCurrent()
            If rl > 0 Then fugl = pp.DW_CalcFugCoeff(Vz, T, P, PropertyPackages.State.Liquid)
            IObj?.SetCurrent()

            ' A compound absent from the feed has a zero mole fraction, and a zero raised to a
            ' positive stoichiometric coefficient makes the whole product zero, which leaves the
            ' residual flat and the solve stuck at no conversion. The activity and fugacity terms
            ' have always been floored here; every other basis reads the same floored composition
            ' now, instead of the raw one.
            i = 0
            For Each s As Compound In tms.Phases(0).Compounds.Values
                If s.MoleFraction > 0.0# Then
                    Vzg(i) = Vz(i)
                Else
                    Vzg(i) = 0.01
                End If
                cpv(i) = fugv(i) * Vzg(i) * P / P0
                cpl(i) = fugl(i) * Vzg(i)
                i += 1
            Next

            prod = 1.0#
            j = 0
            For Each s As Compound In tms.Phases(0).Compounds.Values
                With FlowSheet.Reactions(Me.Reactions(ridx))
                    If .ReactionPhase = PhaseName.Vapor AndAlso .Components.ContainsKey(s.Name) Then
                        Select Case .ReactionBasis
                            Case ReactionBasis.Activity, ReactionBasis.Fugacity
                                basis(j) = cpv(j)
                            Case ReactionBasis.MassFrac
                                basis(j) = pp.AUX_CONVERT_MOL_TO_MASS(Vzg)(j)
                            Case ReactionBasis.MolarFrac
                                basis(j) = Vzg(j)
                            Case ReactionBasis.MolarConc
                                If rhomolv < 0.0 Then rhomolv = MolarDensity(pp, Vz, T, P, PhaseName.Vapor)
                                basis(j) = (Vzg(j) * rhomolv).ConvertFromSI(.EquilibriumReactionBasisUnits)
                            Case ReactionBasis.MassConc
                                If rhomolv < 0.0 Then rhomolv = MolarDensity(pp, Vz, T, P, PhaseName.Vapor)
                                basis(j) = (Vzg(j) * rhomolv * s.ConstantProperties.Molar_Weight / 1000.0).ConvertFromSI(.EquilibriumReactionBasisUnits)
                            Case ReactionBasis.PartialPress
                                basis(j) = (Vzg(j) * fugv(j) * P).ConvertFromSI(.EquilibriumReactionBasisUnits)
                            Case Else
                                Throw New Exception(L10n.T("Selected Reaction Basis is not supported."))
                        End Select
                        prod *= basis(j) ^ .Components(s.Name).StoichCoeff
                    ElseIf .ReactionPhase = PhaseName.Liquid AndAlso .Components.ContainsKey(s.Name) Then
                        Select Case .ReactionBasis
                            Case ReactionBasis.Activity, ReactionBasis.Fugacity
                                basis(j) = cpl(j)
                            Case ReactionBasis.MassFrac
                                basis(j) = pp.AUX_CONVERT_MOL_TO_MASS(Vzg)(j)
                            Case ReactionBasis.MolarFrac
                                basis(j) = Vzg(j)
                            Case ReactionBasis.MolarConc
                                If rhomoll < 0.0 Then rhomoll = MolarDensity(pp, Vz, T, P, PhaseName.Liquid)
                                basis(j) = (Vzg(j) * rhomoll).ConvertFromSI(.EquilibriumReactionBasisUnits)
                            Case ReactionBasis.MassConc
                                If rhomoll < 0.0 Then rhomoll = MolarDensity(pp, Vz, T, P, PhaseName.Liquid)
                                basis(j) = (Vzg(j) * rhomoll * s.ConstantProperties.Molar_Weight / 1000.0).ConvertFromSI(.EquilibriumReactionBasisUnits)
                            Case ReactionBasis.PartialPress
                                basis(j) = (Vzg(j) * fugl(j) * P).ConvertFromSI(.EquilibriumReactionBasisUnits)
                            Case Else
                                Throw New Exception(L10n.T("Selected Reaction Basis is not supported."))
                        End Select
                        prod *= basis(j) ^ .Components(s.Name).StoichCoeff
                    End If
                End With
                j += 1
            Next

            Dim kr, ktot, prodtot As Double

            ktot = 1.0
            prodtot = 1.0

            Dim reaction As IReaction

            reaction = FlowSheet.Reactions(Me.Reactions(ridx))
            kr = reaction.EvaluateK(T + reaction.Approach, pp)

            f = Math.Log(prod / kr)

            FlowSheet.CheckStatus()

            Return f

        End Function

        Private Function FunctionValue2N(x() As Double, ideal As Boolean, IObj As InspectorItem) As Double()

            If Double.IsNaN(x.Sum) Then Throw New Exception(L10n.T("Convergence Error"))

            Dim i, j As Integer

            Dim unscaled_extents(r) As Double

            For i = 0 To r
                Dim val0 = Math.Pow(Math.E, x(i))
                unscaled_extents(i) = Scaler.UnScale(val0, MinVal, MaxVal, 0.0, 1.0)
            Next

            Dim pp As PropertyPackages.PropertyPackage = Me.PropertyPackage

            i = 0
            For Each s As String In N.Keys
                DN(s) = 0
                For j = 0 To r
                    DN(s) += E(i, j) * unscaled_extents(j)
                Next
                i += 1
            Next

            For Each s As String In DN.Keys
                N(s) = N0(s) + DN(s)
            Next

            Dim fw(c), fm(c), sumfm, sum1, sumn, sumw As Double

            N.Values.CopyTo(fm, 0)

            sumfm = Sum(fm) + Ninerts

            sum1 = 0.0#
            sumn = 0.0#
            For Each s As Compound In tms.Phases(0).Compounds.Values
                If Me.ComponentIDs.Contains(s.Name) Then
                    s.MolarFlow = N(s.Name)
                    s.MoleFraction = N(s.Name) / sumfm
                    sum1 += N(s.Name) * s.ConstantProperties.Molar_Weight / 1000
                Else
                    s.MoleFraction = s.MolarFlow / sumfm
                End If
                sumn += s.MolarFlow
            Next

            tms.Phases(0).Properties.molarflow = sumn

            sumw = 0.0#
            For Each s As Compound In tms.Phases(0).Compounds.Values
                If Me.ComponentIDs.Contains(s.Name) Then
                    s.MassFlow = N(s.Name) * s.ConstantProperties.Molar_Weight / 1000
                End If
                s.MassFraction = s.MassFlow / (sum1 + Winerts)
                sumw += s.MassFlow
            Next

            tms.Phases(0).Properties.massflow = sumw

            pp.CurrentMaterialStream = tms

            If ReactorOperationMode = OperationMode.Adiabatic Then
                T = x.Last * 1000.0
                tms.SetTemperature(T)
            End If

            Dim cpv(tms.Phases(0).Compounds.Count - 1), cpl(tms.Phases(0).Compounds.Count - 1), basis(tms.Phases(0).Compounds.Count - 1) As Double
            Dim Vzg(tms.Phases(0).Compounds.Count - 1) As Double
            Dim f(x.Length - 1) As Double

            Dim Vz As Double() = pp.RET_VMOL(PropertyPackages.Phase.Mixture)

            Dim fugv(tms.Phases(0).Compounds.Count - 1), fugl(tms.Phases(0).Compounds.Count - 1), prod(x.Length - 1) As Double

            If ideal Then
                If rv > 0 Then fugv = pp.RET_UnitaryVector()
                If rl > 0 Then fugl = pp.RET_UnitaryVector().MultiplyY(pp.RET_VPVAP(T))
            Else
                IObj?.SetCurrent()
                If rv > 0 Then fugv = pp.DW_CalcFugCoeff(Vz, T, P, PropertyPackages.State.Vapor)
                IObj?.SetCurrent()
                If rl > 0 Then fugl = pp.DW_CalcFugCoeff(Vz, T, P, PropertyPackages.State.Liquid)
                IObj?.SetCurrent()
            End If

            ' A compound absent from the feed has a zero mole fraction, and a zero raised to a
            ' positive stoichiometric coefficient makes the whole product zero, which leaves the
            ' residual flat and the solve stuck at no conversion. The activity and fugacity terms
            ' have always been floored here; every other basis reads the same floored composition
            ' now, instead of the raw one.
            i = 0
            For Each s As Compound In tms.Phases(0).Compounds.Values
                If s.MoleFraction > 0.0# Then
                    Vzg(i) = Vz(i)
                Else
                    Vzg(i) = 0.01
                End If
                cpv(i) = fugv(i) * Vzg(i) * P / P0
                cpl(i) = fugl(i) * Vzg(i)
                i += 1
            Next

            ' Molar density of each phase, computed on first use so the bases that do not need it
            ' do not pay for the extra compressibility factor.
            Dim rhomolv As Double = -1.0, rhomoll As Double = -1.0

            For i = 0 To Me.Reactions.Count - 1
                prod(i) = 1.0#
                j = 0
                For Each s As Compound In tms.Phases(0).Compounds.Values
                    With FlowSheet.Reactions(Me.Reactions(i))
                        If .ReactionPhase = PhaseName.Vapor AndAlso .Components.ContainsKey(s.Name) Then
                            Select Case .ReactionBasis
                                Case ReactionBasis.Activity, ReactionBasis.Fugacity
                                    basis(j) = cpv(j)
                                Case ReactionBasis.MassFrac
                                    basis(j) = pp.AUX_CONVERT_MOL_TO_MASS(Vzg)(j)
                                Case ReactionBasis.MolarFrac
                                    basis(j) = Vzg(j)
                                Case ReactionBasis.MolarConc
                                    If rhomolv < 0.0 Then rhomolv = MolarDensity(pp, Vz, T, P, PhaseName.Vapor)
                                    basis(j) = (Vzg(j) * rhomolv).ConvertFromSI(.EquilibriumReactionBasisUnits)
                                Case ReactionBasis.MassConc
                                    If rhomolv < 0.0 Then rhomolv = MolarDensity(pp, Vz, T, P, PhaseName.Vapor)
                                    basis(j) = (Vzg(j) * rhomolv * s.ConstantProperties.Molar_Weight / 1000.0).ConvertFromSI(.EquilibriumReactionBasisUnits)
                                Case ReactionBasis.PartialPress
                                    basis(j) = (Vzg(j) * fugv(j) * P).ConvertFromSI(.EquilibriumReactionBasisUnits)
                                Case Else
                                    Throw New Exception(L10n.T("Selected Reaction Basis is not supported."))
                            End Select
                            prod(i) *= basis(j) ^ .Components(s.Name).StoichCoeff
                        ElseIf .ReactionPhase = PhaseName.Liquid AndAlso .Components.ContainsKey(s.Name) Then
                            Select Case .ReactionBasis
                                Case ReactionBasis.Activity, ReactionBasis.Fugacity
                                    basis(j) = cpl(j)
                                Case ReactionBasis.MassFrac
                                    basis(j) = pp.AUX_CONVERT_MOL_TO_MASS(Vzg)(j)
                                Case ReactionBasis.MolarFrac
                                    basis(j) = Vzg(j)
                                Case ReactionBasis.MolarConc
                                    If rhomoll < 0.0 Then rhomoll = MolarDensity(pp, Vz, T, P, PhaseName.Liquid)
                                    basis(j) = (Vzg(j) * rhomoll).ConvertFromSI(.EquilibriumReactionBasisUnits)
                                Case ReactionBasis.MassConc
                                    If rhomoll < 0.0 Then rhomoll = MolarDensity(pp, Vz, T, P, PhaseName.Liquid)
                                    basis(j) = (Vzg(j) * rhomoll * s.ConstantProperties.Molar_Weight / 1000.0).ConvertFromSI(.EquilibriumReactionBasisUnits)
                                Case ReactionBasis.PartialPress
                                    basis(j) = (Vzg(j) * fugl(j) * P).ConvertFromSI(.EquilibriumReactionBasisUnits)
                                Case Else
                                    Throw New Exception(L10n.T("Selected Reaction Basis is not supported."))
                            End Select
                            prod(i) *= basis(j) ^ .Components(s.Name).StoichCoeff
                        End If
                    End With
                    j += 1
                Next
            Next

            Dim kr As Double

            Dim reaction As IReaction

            Dim pval = ReturnPenaltyValue()

            For i = 0 To Me.Reactions.Count - 1
                reaction = FlowSheet.Reactions(Me.Reactions(i))
                kr = reaction.EvaluateK(T + reaction.Approach, pp)
                f(i) = Math.Log(Math.Abs(prod(i)) / kr)
                If Math.Abs(pval) > 0.01 Then
                    If PenaltyValueScheme = 0 Then
                    ElseIf PenaltyValueScheme = 1 Then
                        f(i) *= pval
                    ElseIf PenaltyValueScheme = 2 Then
                        If Math.Abs(pval * f(i)) > 1.0 Then
                            f(i) = pval * f(i)
                        Else
                            f(i) = pval / f(i)
                        End If
                    ElseIf PenaltyValueScheme = 3 Then
                        If Math.Abs(f(i)) >= 0.0 And Math.Abs(f(i)) < 1.0 Then
                            f(i) = pval / f(i)
                        Else
                            f(i) = pval * f(i)
                        End If
                    End If
                End If
            Next

            If ReactorOperationMode = OperationMode.Adiabatic Then

                Dim DHr = 0.0

                i = 0
                Do
                    'process reaction i
                    Dim rx = FlowSheet.Reactions(Me.Reactions(i))
                    Dim id(rx.Components.Count - 1) As String
                    Dim stcoef(rx.Components.Count - 1) As Double
                    Dim bcidx As Integer = 0
                    j = 0
                    For Each sb As ReactionStoichBase In rx.Components.Values
                        id(j) = sb.CompName
                        stcoef(j) = sb.StoichCoeff
                        If sb.IsBaseReactant Then bcidx = j
                        j += 1
                    Next
                    'Heat released (or absorbed) (kJ/s = kW) (Ideal Gas)
                    If rx.Components(rx.BaseReactant).StoichCoeff > 0 Then
                        DHr += -rx.ReactionHeat * unscaled_extents(i) * rx.Components(rx.BaseReactant).StoichCoeff / 1000.0
                    Else
                        DHr += rx.ReactionHeat * unscaled_extents(i) * rx.Components(rx.BaseReactant).StoichCoeff / 1000.0
                    End If
                    i += 1
                Loop Until i = Me.Reactions.Count

                Dim Hspec = (Hr0 + Qin)

                tms.Calculate()

                Dim H = tms.GetMassEnthalpy() * tms.GetMassFlow() - DHr

                f(x.Length - 1) = (H - Hspec)

            End If

            FlowSheet.CheckStatus()

            Return f

        End Function

        Private Function FunctionValue2G(ByVal x() As Double) As Double

            Dim i As Integer

            Dim pp As PropertyPackages.PropertyPackage = Me.PropertyPackage

            i = 0
            For Each s As String In N.Keys
                DN(s) = 0
                For j = 0 To r
                    DN(s) += E(i, j) * x(j)
                Next
                i += 1
            Next

            For Each s As String In DN.Keys
                N(s) = N0(s) + DN(s)
                If N(s) < 0.0 Then N(s) = 0.0
            Next

            Dim fw(c), fm(c), sumfm, sum1, sumn, sumw As Double

            N.Values.CopyTo(fm, 0)

            sumfm = Sum(fm) + Ninerts

            sum1 = 0
            sumn = 0
            For Each s As Compound In tms.Phases(0).Compounds.Values
                If Me.ComponentIDs.Contains(s.Name) Then
                    s.MolarFlow = N(s.Name)
                    s.MoleFraction = N(s.Name) / sumfm
                    sum1 += N(s.Name) * s.ConstantProperties.Molar_Weight / 1000
                Else
                    s.MoleFraction = s.MolarFlow / sumfm
                End If
                sumn += s.MolarFlow
            Next

            tms.Phases(0).Properties.molarflow = sumn

            sumw = 0
            For Each s As Compound In tms.Phases(0).Compounds.Values
                If Me.ComponentIDs.Contains(s.Name) Then
                    s.MassFlow = N(s.Name) * s.ConstantProperties.Molar_Weight / 1000
                End If
                s.MassFraction = s.MassFlow / (sum1 + Winerts)
                sumw += s.MassFlow
            Next

            tms.Phases(0).Properties.massflow = sumw

            pp.CurrentMaterialStream = tms
            tms.Calculate(True, True)
            pp.CurrentMaterialStream = tms

            Dim G = tms.Phases(0).Properties.gibbs_free_energy.GetValueOrDefault * tms.Phases(0).Properties.molecularWeight.GetValueOrDefault * tms.Phases(0).Properties.molarflow.GetValueOrDefault / 1000
            Dim Gf = pp.AUX_DELGFM_T(pp.AUX_CONVERT_MOL_TO_MASS(tms.GetOverallComposition()), tms.GetTemperature()) * tms.GetOverallMolecularWeight() * 8.314 * tms.GetTemperature() * tms.Phases(0).Properties.molarflow.GetValueOrDefault / 1000

            Return Gf + G

        End Function

        Private Function FunctionValue2G() As Double

            Dim i As Integer

            Dim pp As PropertyPackages.PropertyPackage = Me.PropertyPackage

            pp.CurrentMaterialStream = tms
            tms.SpecType = StreamSpec.Temperature_and_Pressure
            tms.Calculate(True, True)
            pp.CurrentMaterialStream = tms

            Dim G = tms.Phases(0).Properties.gibbs_free_energy.GetValueOrDefault * tms.Phases(0).Properties.molecularWeight.GetValueOrDefault * tms.Phases(0).Properties.molarflow.GetValueOrDefault / 1000
            Dim Gf = pp.AUX_DELGFM_T(pp.AUX_CONVERT_MOL_TO_MASS(tms.GetOverallComposition()), tms.GetTemperature()) * tms.GetOverallMolecularWeight() * 8.314 * tms.GetTemperature() * tms.Phases(0).Properties.molarflow.GetValueOrDefault / 1000

            Return Gf + G

        End Function


        Private Function ReturnPenaltyValue() As Double

            'calculate penalty functions for constraint variables

            Dim i As Integer
            Dim n As Integer = tms.Phases(0).Compounds.Count - 1

            Dim con_lc(n), con_uc(n), con_val(n) As Double
            Dim pen_val As Double = 0
            Dim delta1, delta2 As Double

            i = 0
            For Each comp As Compound In tms.Phases(0).Compounds.Values
                con_lc(i) = 0.0#
                con_uc(i) = 1.0#
                con_val(i) = comp.MoleFraction.GetValueOrDefault
                i += 1
            Next

            pen_val = 0
            For i = 0 To n
                delta1 = con_val(i) - con_lc(i)
                delta2 = con_val(i) - con_uc(i)
                If delta1 < 0 Then
                    pen_val += delta1 * 100 * (i + 1) ^ 2
                ElseIf delta2 > 1 Then
                    pen_val += delta2 * 100 * (i + 1) ^ 2
                Else
                    pen_val += 0.0#
                End If
            Next

            If Double.IsNaN(pen_val) Then pen_val = 0.0#

            Return pen_val

        End Function

#End Region

        ''' <summary>Creates a deep copy of this reactor via XML serialization.</summary>
        Public Overrides Function CloneXML() As Object
            Dim obj As ICustomXMLSerialization = New Reactor_Equilibrium()
            obj.LoadData(Me.SaveData)
            Return obj
        End Function

        ''' <summary>Initializes a new default instance of the <see cref="Reactor_Equilibrium"/> class.</summary>
        Public Sub New()

            MyBase.New()

            OutletTemperature = 0.0

        End Sub

        ''' <summary>
        ''' Initializes a new instance of the <see cref="Reactor_Equilibrium"/> class with a name and description.
        ''' </summary>
        ''' <param name="name">The display name of the equilibrium reactor.</param>
        ''' <param name="description">A brief description of the equilibrium reactor.</param>
        Public Sub New(ByVal name As String, ByVal description As String)

            MyBase.New()
            Me.ComponentName = name
            Me.ComponentDescription = description

            Me.ComponentIDs = New List(Of String)

            OutletTemperature = 0.0

        End Sub

        ''' <summary>Validates that inlet and outlet streams are connected before calculation.</summary>
        Public Overrides Sub Validate()

            If Not Me.GraphicObject.InputConnectors(0).IsAttached Then
                Throw New Exception(FlowSheet.GetTranslatedString("Nohcorrentedematriac10"))
            ElseIf Not Me.GraphicObject.OutputConnectors(0).IsAttached Then
                Throw New Exception(FlowSheet.GetTranslatedString("Nohcorrentedematriac11"))
            ElseIf Not Me.GraphicObject.OutputConnectors(1).IsAttached Then
                Throw New Exception(FlowSheet.GetTranslatedString("Nohcorrentedematriac11"))
            End If

        End Sub

        ''' <summary>Registers the dynamic properties for dynamic simulation mode.</summary>
        Public Overrides Sub CreateDynamicProperties()

            AddDynamicProperty("Operating Pressure (Dynamics)", L10n.T("Current Operating Pressure"), 0, UnitOfMeasure.pressure, 1.0.GetType())
            AddDynamicProperty("Liquid Level", L10n.T("Current Liquid Level"), 0, UnitOfMeasure.distance, 1.0.GetType())
            AddDynamicProperty("Volume", L10n.T("Reactor Volume"), 1, UnitOfMeasure.volume, 1.0.GetType())
            AddDynamicProperty("Height", L10n.T("Available Height for Liquid"), 2, UnitOfMeasure.distance, 1.0.GetType())
            AddDynamicProperty("Minimum Pressure", L10n.T("Minimum Dynamic Pressure for this Unit Operation."), 101325, UnitOfMeasure.pressure, 1.0.GetType())
            AddDynamicProperty("Initialize using Inlet Stream", L10n.T("Initializes the Reactor's available space with information from the inlet stream, if the vessel content is null."), 0, UnitOfMeasure.none, True.GetType())
            AddDynamicProperty("Reset Contents", L10n.T("Discards the current holdup at the next run step and builds it again as on a first run (see Initialize using Inlet Stream)."), 0, UnitOfMeasure.none, True.GetType())
            RemoveDynamicProperty("Reset Content")

        End Sub

        Private prevM, currentM As Double

        ''' <summary>Executes one dynamic simulation time step for the equilibrium reactor.</summary>
        Public Overrides Sub RunDynamicModel()

            Dim integratorID = FlowSheet.DynamicsManager.ScheduleList(FlowSheet.DynamicsManager.CurrentSchedule).CurrentIntegrator
            Dim integrator = FlowSheet.DynamicsManager.IntegratorList(integratorID)

            Dim timestep = integrator.IntegrationStep.TotalSeconds

            If integrator.RealTime Then timestep = Convert.ToDouble(integrator.RealTimeStepMs) / 1000.0

            Dim ims1 As MaterialStream = GetInletMaterialStream(0)

            Dim oms1 As MaterialStream = GetOutletMaterialStream(0)
            Dim oms2 As MaterialStream = GetOutletMaterialStream(1)

            Dim es As EnergyStream = GetInletEnergyStream(1)

            Dim Height As Double = GetDynamicProperty("Height")
            Dim Pressure As Double
            Dim Pmin = GetDynamicProperty("Minimum Pressure")
            Dim InitializeFromInlet As Boolean = GetDynamicProperty("Initialize using Inlet Stream")

            Dim Reset As Boolean = GetDynamicProperty("Reset Contents")

            Dim Volume As Double = GetDynamicProperty("Volume")

            If Reset Then
                AccumulationStream = Nothing
                SetDynamicProperty("Reset Contents", 0)
            End If

            If AccumulationStream Is Nothing Then

                If InitializeFromInlet Then

                    AccumulationStream = ims1.CloneXML

                Else

                    AccumulationStream = ims1.Subtract(oms1, timestep)
                    If oms2 IsNot Nothing Then AccumulationStream = AccumulationStream.Subtract(oms2, timestep)

                End If

                Dim density = AccumulationStream.Phases(0).Properties.density.GetValueOrDefault

                AccumulationStream.SetMassFlow(density * Volume)
                AccumulationStream.SpecType = StreamSpec.Temperature_and_Pressure
                AccumulationStream.PropertyPackage = PropertyPackage
                AccumulationStream.PropertyPackage.CurrentMaterialStream = AccumulationStream
                AccumulationStream.Calculate()

            Else

                AccumulationStream.SetFlowsheet(FlowSheet)
                AccumulationStream = AccumulationStream.Add(ims1, timestep)
                AccumulationStream.PropertyPackage.CurrentMaterialStream = AccumulationStream
                AccumulationStream.Calculate()
                AccumulationStream = AccumulationStream.Subtract(oms1, timestep)
                If oms2 IsNot Nothing Then AccumulationStream = AccumulationStream.Subtract(oms2, timestep)
                If AccumulationStream.GetMassFlow <= 0.0 Then AccumulationStream.SetMassFlow(0.0)

            End If

            AccumulationStream.SetFlowsheet(FlowSheet)

            ' Calculate Temperature

            Dim Qval, Ha, Wa As Double

            Ha = AccumulationStream.GetMassEnthalpy
            Wa = AccumulationStream.GetMassFlow

            If es IsNot Nothing Then Qval = es.EnergyFlow.GetValueOrDefault

            'If Qval <> 0.0 Then

            '    If Wa > 0 Then

            '        AccumulationStream.SetMassEnthalpy(Ha + Qval * timestep / Wa)

            '        AccumulationStream.SpecType = StreamSpec.Pressure_and_Enthalpy

            '        AccumulationStream.PropertyPackage = PropertyPackage
            '        AccumulationStream.PropertyPackage.CurrentMaterialStream = AccumulationStream

            '        If integrator.ShouldCalculateEquilibrium Then

            '            AccumulationStream.Calculate(True, True)

            '        End If

            '    End If

            'End If

            'calculate pressure

            Dim M = AccumulationStream.GetMolarFlow()

            Dim Temperature = AccumulationStream.GetTemperature()

            Pressure = AccumulationStream.GetPressure()

            'm3/mol

            prevM = currentM

            currentM = Volume / M

            PropertyPackage.CurrentMaterialStream = AccumulationStream

            Dim LiquidVolume, RelativeLevel As Double

            If AccumulationStream.GetPressure > Pmin Then

                If prevM = 0.0 Or integrator.ShouldCalculateEquilibrium Then

                    Dim result As IFlashCalculationResult

                    result = PropertyPackage.CalculateEquilibrium2(FlashCalculationType.VolumeTemperature, currentM, Temperature, Pressure)

                    Pressure = result.CalculatedPressure

                    LiquidVolume = AccumulationStream.Phases(3).Properties.volumetric_flow.GetValueOrDefault

                    RelativeLevel = LiquidVolume / Volume

                    SetDynamicProperty("Liquid Level", RelativeLevel * Height)

                Else

                    Pressure = currentM / prevM * Pressure

                End If

            Else

                Pressure = Pmin

                LiquidVolume = 0.0

                RelativeLevel = LiquidVolume / Volume

                SetDynamicProperty("Liquid Level", RelativeLevel * Height)

            End If

            AccumulationStream.SetPressure(Pressure)
            AccumulationStream.SpecType = StreamSpec.Temperature_and_Pressure

            AccumulationStream.PropertyPackage = PropertyPackage
            AccumulationStream.PropertyPackage.CurrentMaterialStream = AccumulationStream

            If integrator.ShouldCalculateEquilibrium And Pressure > 0.0 Then

                AccumulationStream.Calculate(True, True)

            End If

            SetDynamicProperty("Operating Pressure", Pressure)

            Calculate(True)

            OutletTemperature = AccumulationStream.GetTemperature()

            DeltaT = OutletTemperature - ims1.GetTemperature()

            DeltaP = AccumulationStream.GetPressure() - ims1.GetPressure()

            DeltaQ = (AccumulationStream.GetMassEnthalpy() - ims1.GetMassEnthalpy()) * ims1.GetMassFlow()

            ' comp. conversions

            For Each sb As Compound In ims1.Phases(0).Compounds.Values
                If ComponentConversions.ContainsKey(sb.Name) > 0 Then
                    Dim n0 = ims1.Phases(0).Compounds(sb.Name).MolarFlow.GetValueOrDefault()
                    Dim nf = AccumulationStream.Phases(0).Compounds(sb.Name).MolarFlow.GetValueOrDefault()
                    ComponentConversions(sb.Name) = Math.Abs(n0 - nf) / nf
                End If
            Next

        End Sub

        Private Mode As Integer = 1

        ''' <summary>
        ''' Performs the equilibrium reactor calculation by minimising Gibbs free energy along
        ''' the reaction-extent coordinates and solving the energy balance.
        ''' </summary>
        ''' <param name="args">Optional. If <c>True</c>, indicates a dynamic-mode call.</param>
        ''' <summary>
        ''' The loop tolerances bound a sum of squared residuals, so anything at 0.1 or above lets the
        ''' solver stop at its starting point and the reactor never responds to a change in conditions
        ''' (a sensitivity sweep then shows a staircase). Files edited on a comma-decimal locale by
        ''' earlier 10.2 builds carry exactly 1 here ("0,001" read as 1), so such values are put back
        ''' to the defaults instead of being honoured.
        ''' </summary>
        Private Sub SanitizeTolerances(flowsheet As IFlowsheet)
            Dim fixedAny As Boolean = False
            If Not (InternalLoopTolerance > 0.0 AndAlso InternalLoopTolerance < 0.1) Then
                InternalLoopTolerance = 0.001
                fixedAny = True
            End If
            If Not (ExternalLoopTolerance > 0.0 AndAlso ExternalLoopTolerance < 0.1) Then
                ExternalLoopTolerance = 0.01
                fixedAny = True
            End If
            If fixedAny AndAlso flowsheet IsNot Nothing Then
                flowsheet.ShowMessage(L10n.T("{0}: the convergence tolerances were too loose for the solver to move from its starting point and were reset to 0.001 (internal) and 0.01 (external).", GraphicObject?.Tag), IFlowsheet.MessageType.Warning)
            End If
        End Sub

        Public Overrides Sub Calculate(Optional ByVal args As Object = Nothing)

            SanitizeTolerances(FlowSheet)


            'PenaltyValueScheme = 0
            'Calculate_Relaxation()

            Dim dynamics As Boolean = args IsNot Nothing AndAlso CBool(args)

            Dim HasError As Boolean = True
            Try
                PenaltyValueScheme = 0
                Calculate_Internal(args)
                HasError = False
            Catch ex As Exception
                HasError = True
            End Try
            If HasError AndAlso UsePreviousSolution AndAlso Not dynamics AndAlso PreviousReactionExtents.Count > 0 Then
                ' the previous solution led the solver nowhere: start again from the default estimates
                PreviousReactionExtents.Clear()
                Try
                    PenaltyValueScheme = 0
                    Calculate_Internal(args)
                    HasError = False
                Catch ex As Exception
                    HasError = True
                End Try
            End If
            If HasError Then
                Try
                    PenaltyValueScheme = 1
                    Calculate_Internal(args)
                    HasError = False
                Catch ex As Exception
                    HasError = True
                End Try
                If HasError Then
                    Try
                        PenaltyValueScheme = 2
                        Calculate_Internal(args)
                        HasError = False
                    Catch ex As Exception
                        HasError = True
                    End Try
                    If HasError Then
                        PenaltyValueScheme = 3
                        Calculate_Internal(args)
                    End If
                End If
            End If

        End Sub

        ''' <summary>Internal solver that minimises Gibbs energy using IPOPT or simplex to find the equilibrium extents.</summary>
        Public Sub Calculate_Internal(Optional ByVal args As Object = Nothing)

            Dim dynamics As Boolean = False

            If args IsNot Nothing Then dynamics = args

            Qin = 0.0

            'energy stream
            Qin = InletHeatInput()

            Dim DRW = GetDebugWriter()

            Dim IObj As InspectorItem = Host.GetNewInspectorItem()

            Host.CheckAndAdd(IObj, "", "Calculate", If(GraphicObject IsNot Nothing, GraphicObject.Tag, "Temporary Object") & " (" & GetDisplayName() & ")", GetDisplayName() & " Calculation Routine", True)

            IObj?.SetCurrent

            IObj?.Paragraphs.Add("The calculation of chemical equilibrium at specified temperature and pressure is in many ways similar to the calculation of phase equilibrium. In both cases the equilibrium state corresponds to a global minimum of the Gibbs energy subject to a set of material balance constraints.")

            IObj?.Paragraphs.Add("For the phase equilibrium calculation these constraints represent component material balances, and they are usually eliminated explicitly by calculating the molar component amounts in one of the equilibrium phases from that in the other. A similar procedure can be used to convert the chemical equilibrium calculation to an unconstrained optimization problem, through the use of the 'reaction extents' formulation which ensures automatic satisfaction of all material balance constraints.")

            IObj?.Paragraphs.Add("<h3>Chemical reaction equilibrium</h3>")

            IObj?.Paragraphs.Add("In phase equilibrium calculations for a given feed at specified temperature and pressure a material balance must be satisfied for each component in the mixture, the total amount in the combined product phases being identical to that in the feed. When chemical reactions occur, additional degrees of freedom are available, resulting in a set of material balance constraints, which is smaller than the number of components in the mixture.")

            IObj?.Paragraphs.Add("The mixture composition at chemical equilibrium at constant T and p satisfies the condition of minimum Gibbs energy,")

            IObj?.Paragraphs.Add("<m>\min G = \min \sum\limits_{i=1}^{C}{n_i\mu _i} </m>")

            IObj?.Paragraphs.Add("subject to a set of M < C material balance constraints. In addition we must require that")

            IObj?.Paragraphs.Add("<m>n_i \geq 0, i=1,2,...,C</m>")

            IObj?.Paragraphs.Add("The material balance constraints can be formulated in different ways, and the most important formulations are outlined below. To illustrate the concepts, we shall consider a specific example, the combustion of a mixture of 1 mole propane (C3H8) and 5 moles oxygen (02), at 2200 K, 4.0 MPa. Under these conditions the reaction mixture is assumed to contain the following species (components) at equilibrium: C02 (1), CO (2), H20 (3), 02 (4), H2 (5), O (6), H (7) and OH (8).")

            IObj?.Paragraphs.Add("Independent chemical reactions and reaction extents ")

            IObj?.Paragraphs.Add("One approach eliminates the material balance constraints by formulating a complete set of independent chemical reactions between the mixture components. In our example, the following reactions could be chosen:")

            IObj?.Paragraphs.Add("2CO2 <--> 2CO + O2")
            IObj?.Paragraphs.Add("2H2O <--> 2H2 + O2")
            IObj?.Paragraphs.Add("H2 <--> 2H")
            IObj?.Paragraphs.Add("O2 <--> 2O")
            IObj?.Paragraphs.Add("H2 + O2 <--> 2OH")

            IObj?.Paragraphs.Add("Each reaction is characterized by a stoichiometric vector, <mi>\nu</mi>, where the i'th element of the vector represents the stoichiometric coefficient of component i in the reaction, with a negative sign for components on the left hand side and positive on the right hand side. Thus,")

            IObj?.Paragraphs.Add("<m>\nu_1=(-2,2,0,1,0,0,0,0)^T</m>")

            IObj?.Paragraphs.Add("The chosen set of chemical reactions must have linearly independent stoichiometric vectors, i.e., none of the reactions may be linear combinations of other reactions. If e.g. the reaction")

            IObj?.Paragraphs.Add("C02 + H2 <-->	CO + H2O")

            IObj?.Paragraphs.Add("was chosen a candidate for a potential 6th reaction, its stoichiometric vector")

            IObj?.Paragraphs.Add("<m>\nu_6=(-1,1,1,0,-1,0,0,0)^T</m>")

            IObj?.Paragraphs.Add("shows that the choice is illegal, since <mi>\nu_6=1/2(\nu_1-\nu_2)</mi>.")

            IObj?.Paragraphs.Add("The R (here, R = 5) stoichiometric vectors are combined into an C x R matrix E, given by")

            IObj?.Paragraphs.Add("<m>\mathbf{E}=(\nu_1,\nu_2,...,\nu_R)</m>")

            IObj?.Paragraphs.Add("A test for linear independence of the stoichiometric vectors is that the matrix E must be of rank R. Given an initial composition vector <mi>\nu_0</mi> consistent with the overall feed composition, the vector of moles n can be written in the general form")

            IObj?.Paragraphs.Add("<m>\mathbf{n}=\mathbf{n_0}+\sum\limits_{k=1}^{R}{\nu_k\zeta_k} </m>")

            IObj?.Paragraphs.Add("or")

            IObj?.Paragraphs.Add("<m>\mathbf{n}=\mathbf{n_0}+\mathbf{E}\zeta</m>")

            IObj?.Paragraphs.Add("where <mi>\zeta_k</mi> is called the extent of the k'th reaction.")

            IObj?.Paragraphs.Add("The composition vector no can be chosen as the feed composition, if all components present in the feed are also found in the equilibrium mixture. For the present example, the equilibrium concentration of propane is likely to be extremely small (below 10-30) and propane is therefore not included in the vector of possible product components. Some consistent choices of no are")

            IObj?.Paragraphs.Add("<m>\mathbf{n_0}=(3,0,4,0,0,0,0,0)^T</m>")

            IObj?.Paragraphs.Add("(3 moles C02, 4 moles H20) or")

            IObj?.Paragraphs.Add("<m>\mathbf{n_0}=(0,3,0,3.5,4,0,0,0)^T</m>")

            IObj?.Paragraphs.Add("(3 moles CO, 3.5 moles 02, 4 moles H2). An alternative possibility is of course to introduce C3H8 as an additional component in the reaction mixture, together with a reaction involving propane, e.g.")

            IObj?.Paragraphs.Add("C3H8 +502 <--> 3C02 + 4H20")

            IObj?.Paragraphs.Add("in which case the feed composition is chosen as the no-vector.")

            IObj?.Paragraphs.Add("The substitution of the mole vector enables us to formulate the equilibrium calculation in terms of the R independent variable <mi>\zeta _k</mi>, i.e.,")

            IObj?.Paragraphs.Add("<m>\min G=\min G(\mathbf{n}(\zeta _k))</m>")

            IObj?.Paragraphs.Add("At equilibrium the derivatives of G with respect to the reaction extents must equal zero")

            IObj?.Paragraphs.Add("<m>\frac{\partial G}{\partial \zeta_k}=\sum\limits_{i=1}^{C}{\frac{\partial G}{\partial n_i}\frac{\partial n_i}{\partial \zeta_k}}=\sum\limits_{i=1}^{C}{\mu_iE_{i,k}}=0,\space k=1,2,...,R</m>")

            IObj?.Paragraphs.Add("Any suitable procedure can be used for G, and the approach based on reaction extents can be used without essential differences for ideal as well as for non-ideal mixtures.")

            IObj?.Paragraphs.Add("The reaction extent approach is best suited for problems where the number of independent reactions is small, or where the mixture is highly nonideal.")

            IObj?.Paragraphs.Add("<h2>DWSIM Procedure</h2>")

            IObj?.Paragraphs.Add("DWSIM uses an inner loop to converge the reaction extents using information about the equilibrium constant for each reaction,")

            IObj?.Paragraphs.Add("<m>\ln K = \prod{basis^\nu}</m>")

            IObj?.Paragraphs.Add("where K is the equilibrium constant, 'basis' is the reaction basis for each reaction compound (i.e. activity, fugacity, partial pressure, etc.), and <mi>\nu</mi> is the stoichiometric coefficient.")

            IObj?.Paragraphs.Add("<h2>Calculated Parameters</h2>")

            Dim i, j As Integer

            If Me.Conversions Is Nothing Then Me.m_conversions = New Dictionary(Of String, Double)
            If Me.ReactionExtents Is Nothing Then Me.ReactionExtents = New Dictionary(Of String, Double)
            If Me.ComponentConversions Is Nothing Then Me.m_componentconversions = New Dictionary(Of String, Double)

            Me.Validate()

            Me.Reactions.Clear()
            Me.ReactionExtents.Clear()
            Me.Conversions.Clear()
            Me.ComponentConversions.Clear()
            Me.DeltaQ = 0.0#
            Me.DeltaT = 0.0#

            Dim rx As Reaction
            Dim ims As MaterialStream

            If dynamics Then
                ims = AccumulationStream.Clone()
            Else
                ims = GetInletMaterialStream(0).Clone()
            End If

            Dim pp As PropertyPackages.PropertyPackage = Me.PropertyPackage
            Dim ppr As New PropertyPackages.RaoultPropertyPackage()

            DRW?.AppendLine(String.Format("Calculation Mode: {0}", ReactorOperationMode))
            DRW?.AppendLine(String.Format("Defined Outlet Temperature: {0} K", OutletTemperature))
            DRW?.AppendLine(String.Format("Defined Pressure Drop: {0} Pa", DeltaP.GetValueOrDefault()))
            DRW?.AppendLine()

            DRW?.AppendLine("Inlet Material Stream: " + GetInletMaterialStream(0).ToString())
            DRW?.AppendLine()

            ims.SetFlowsheet(Me.FlowSheet)
            ims.SetPropertyPackage(PropertyPackage)

            For Each comp In ims.Phases(0).Compounds.Values
                If comp.ConstantProperties.IG_Enthalpy_of_Formation_25C = 0.0 And comp.ConstantProperties.OriginalDB <> "ChemSep" Then
                    If FlowSheet IsNot Nothing Then
                        FlowSheet.ShowMessage(L10n.T("Enthalpy of Formation data for compound '{0}' is missing or equal to 0, may impact equilibrium/composition calculations.", comp.Name), IFlowsheet.MessageType.Warning)
                    End If
                End If
                If comp.ConstantProperties.IG_Gibbs_Energy_of_Formation_25C = 0.0 And comp.ConstantProperties.OriginalDB <> "ChemSep" Then
                    If FlowSheet IsNot Nothing Then
                        FlowSheet.ShowMessage(L10n.T("Gibbs Energy of Formation data for compound '{0}' is missing or equal to 0, may impact equilibrium/composition calculations.", comp.Name), IFlowsheet.MessageType.Warning)
                    End If
                End If
            Next

            'Reactants Enthalpy (kJ/kg * kg/s = kW) (ISOTHERMIC)

            Hr0 = ims.Phases(0).Properties.enthalpy.GetValueOrDefault * ims.Phases(0).Properties.massflow.GetValueOrDefault

            Dim tmp As IFlashCalculationResult

            'Copy results to upstream MS

            Dim xl, xv, H, S, wtotalx, wtotaly As Double
            pp.CurrentMaterialStream = ims

            T0 = ims.Phases(0).Properties.temperature.GetValueOrDefault
            ims.Phases(0).Properties.pressure -= DeltaP.GetValueOrDefault
            P = ims.Phases(0).Properties.pressure.GetValueOrDefault
            P0 = 101325

            Select Case Me.ReactorOperationMode
                Case OperationMode.Adiabatic
                    If OutletTemperatureIsEstimate AndAlso OutletTemperature > 0.0 Then
                        T = OutletTemperature
                        OutletTemperatureIsEstimate = False
                    ElseIf Tab.HasValue Then
                        T = Tab.Value
                    ElseIf OutletTemperature > 0.0 Then
                        T = OutletTemperature
                    Else
                        T = T0
                    End If
                Case OperationMode.Isothermic
                    T = T0
                Case OperationMode.OutletTemperature
                    T = OutletTemperature
            End Select

            'check active reactions (equilibrium only) in the reaction set

            For Each rxnsb As ReactionSetBase In FlowSheet.ReactionSets(Me.ReactionSetID).Reactions.Values
                If FlowSheet.Reactions(rxnsb.ReactionID).ReactionType = ReactionType.Equilibrium And rxnsb.IsActive Then
                    Me.Reactions.Add(rxnsb.ReactionID)
                    Me.ReactionExtents.Add(rxnsb.ReactionID, 0)
                End If
            Next

            pp.CurrentMaterialStream = ims
            ppr.CurrentMaterialStream = ims

            'initial estimates for reaction extents

            tms = ims.Clone()
            tms.DefinedFlow = FlowSpec.Mass
            tms.SetFlowsheet(ims.FlowSheet)

            Me.ComponentConversions.Clear()
            Me.ComponentIDs = New List(Of String)

            'r: number of reactions
            'c: number of components
            'i,j: iterators

            i = 0
            For Each rxid As String In Me.Reactions
                rx = FlowSheet.Reactions(rxid)
                If Not rx.Components.ContainsKey(rx.BaseReactant) Then
                    Throw New Exception(L10n.T("A base reactant isn't defined for reaction '{0}'.", rx.Name))
                End If
                j = 0
                For Each comp As ReactionStoichBase In rx.Components.Values
                    If Not Me.ComponentIDs.Contains(comp.CompName) Then
                        Me.ComponentIDs.Add(comp.CompName)
                        Me.ComponentConversions.Add(comp.CompName, 0)
                    End If
                    j += 1
                Next
                i += 1
            Next

            r = Me.Reactions.Count - 1
            c = Me.ComponentIDs.Count - 1

            ReDim E(c, r)

            'E: matrix of stoichometric coefficients

            i = 0
            For Each rxid As String In Me.Reactions
                rx = FlowSheet.Reactions(rxid)
                j = 0
                For Each cname As String In Me.ComponentIDs
                    If rx.Components.ContainsKey(cname) Then
                        E(j, i) = rx.Components(cname).StoichCoeff
                    Else
                        E(j, i) = 0.0
                    End If
                    j += 1
                Next
                i += 1
            Next

            Dim fm0(c), N0tot, W0tot, wm0 As Double

            N0.Clear()
            DN.Clear()
            N.Clear()

            For Each cname As String In Me.ComponentIDs
                N0.Add(cname, ims.Phases(0).Compounds(cname).MolarFlow.GetValueOrDefault)
                DN.Add(cname, 0)
                N.Add(cname, ims.Phases(0).Compounds(cname).MolarFlow.GetValueOrDefault)
                wm0 += ims.Phases(0).Compounds(cname).MassFlow.GetValueOrDefault
            Next

            N0.Values.CopyTo(fm0, 0)

            N0tot = ims.Phases(0).Properties.molarflow.GetValueOrDefault
            W0tot = ims.Phases(0).Properties.massflow.GetValueOrDefault

            Ninerts = N0tot - Sum(fm0)
            Winerts = W0tot - wm0

            Dim lbound(Me.ReactionExtents.Count - 1) As Double
            Dim ubound(Me.ReactionExtents.Count - 1) As Double

            Dim bounds As New List(Of Double)

            i = 0
            For Each rxid As String In Me.Reactions
                rx = FlowSheet.Reactions(rxid)
                For Each comp As ReactionStoichBase In rx.Components.Values
                    bounds.Add(Math.Abs(N0(comp.CompName) / comp.StoichCoeff))
                Next
                i += 1
            Next

            i = 0
            For Each rxid As String In Me.Reactions
                lbound(i) = -bounds.Max
                ubound(i) = bounds.Max
                i += 1
            Next

            Dim m As Integer = 0

            Dim REx(r), REx0(r) As Double

            If (UsePreviousSolution Or dynamics) And PreviousReactionExtents.Count > 0 Then
                REx = PreviousReactionExtents.Values.ToArray()
                REx0 = PreviousReactionExtents.Values.ToArray()
            Else
                'estimate initial extents
                i = 0
                For Each rxid As String In Me.Reactions
                    rx = FlowSheet.Reactions(rxid)
                    Dim keq = rx.EvaluateK(T + rx.Approach, pp)
                    If keq > 1000000 Then
                        If rx.Components(rx.BaseReactant).StoichCoeff > 0 Then
                            Dim reactant0 = rx.Components.Values.Where(Function(c) c.StoichCoeff < 0).First()
                            REx(i) = -N0(reactant0.CompName) / reactant0.StoichCoeff
                        Else
                            REx(i) = -N0(rx.BaseReactant) / rx.Components(rx.BaseReactant).StoichCoeff
                        End If
                    ElseIf keq < 0.00001 Then
                        If rx.Components(rx.BaseReactant).StoichCoeff < 0 Then
                            Dim product0 = rx.Components.Values.Where(Function(c) c.StoichCoeff > 0).First()
                            REx(i) = -N0(product0.CompName) / product0.StoichCoeff
                        Else
                            REx(i) = -N0(rx.BaseReactant) / rx.Components(rx.BaseReactant).StoichCoeff
                        End If
                    End If
                    If REx(i) < lbound(i) Then REx(i) = lbound(i)
                    If REx(i) > ubound(i) Then REx(i) = ubound(i)
                    i += 1
                Next
            End If


            Dim estimate As Interfaces.IConvergenceHelperResponse = Nothing

            If Settings.AIAssistedConvergenceLevel > 0 Then

                estimate = DWSIM.SharedClasses.AI.ConvergenceAssistant.SolutionProvider?.GetSolutionEstimate(
                   New DWSIM.AI.ConvergenceAssistant.Classes.ConvergenceHelperRequest With {
                   .CompoundNames = N.Keys.ToArray(),
                   .NumberOfCompounds = N.Count,
                   .MixtureMolarFlows = N.Values.ToArray(),
                   .ModelName = pp.ComponentName,
                   .Pressure = P,
                   .Temperature = T,
                   .RequestType = If(ReactorOperationMode = OperationMode.Isothermic,
                                    Interfaces.ConvergenceHelperRequestType.EquilibriumReactorIsothermic,
                                    Interfaces.ConvergenceHelperRequestType.EquilibriumReactorAdiabatic)
               })

                If estimate IsNot Nothing And (Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates Or
                    Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions Or
                    Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions_2Pass) Then

                    If ReactorOperationMode = OperationMode.Adiabatic Then
                        T = estimate.Temperature2
                        ims.SetTemperature(T)
                        tms.SetTemperature(T)
                    End If

                    REx = estimate.ReactionExtents

                End If

            End If

            IObj?.Paragraphs.Add(String.Format("Initial Estimates for Reaction Extents: {0}", REx.ToMathArrayString))

            Dim g0, g1 As Double

            Dim RExNR(REx.Length - 1) As Double

            IObj?.SetCurrent

            g0 = FunctionValue2G(RExNR)

            IObj?.SetCurrent

            IObj?.Paragraphs.Add(String.Format("Initial Gibbs Energy: {0}", g0))

            DRW?.AppendLine()
            DRW?.AppendLine(String.Format("Initial Gibbs Energy: {0}", g0))
            DRW?.AppendLine(String.Format("Initial Estimate for Reaction Extents: {0}", REx.ToArrayString()))
            DRW?.AppendLine()

            Me.InitialGibbsEnergy = g0

            MinVal = Math.Min(lbound.Min, REx.Min)
            MaxVal = Math.Max(ubound.Max, REx.Max)

            Dim CalcFinished As Boolean = False

            Dim TLast As Double = T0 'remember T for iteration loops
            Dim cnt As Integer = 0

            Dim errval, penval As Double

            rv = Reactions.Where(Function(rx0) FlowSheet.Reactions(rx0).ReactionPhase = PhaseName.Vapor).Count
            rl = Reactions.Where(Function(rx0) FlowSheet.Reactions(rx0).ReactionPhase = PhaseName.Liquid).Count

            DRW?.AppendLine(String.Format("[External Iteration {0}] Temperature Estimate: {1} K", cnt, T))

            Dim IObj2 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj2, "", "Calculate", "Equilibrium Reactor Convergence Temperature Loop Iteration #" & cnt, "", True)

            'solve using newton's method

            Dim x(r), newx(r) As Double

            Dim niter As Integer

            x = REx
            niter = 0
            NoPenVal = False

            ' a pass that starts where the last one ended and doesn't lower the error repeats it, so the
            ' loop stops after three such passes in a row instead of running to the maximum iterations
            Dim errprev As Double = Double.MaxValue
            Dim stalledPasses As Integer = 0

            Try

                Do

                    IObj2?.SetCurrent

                    Dim IObj3 As InspectorItem = Host.GetNewInspectorItem()

                    Inspector.Host.CheckAndAdd(IObj3, "", "Calculate", "Equilibrium Reactor Reaction Extents Convergence Loop Iteration #" & niter, "", True)

                    IObj3?.SetCurrent

                    IObj3?.Paragraphs.Add(String.Format("Tentative Reaction Extents: {0}", x.ToMathArrayString()))

                    DRW?.AppendLine(String.Format("[Internal Iteration {0}] Tentative Reaction Extents: {1}", niter, x.ToArrayString()))

                    Dim xs As Double

                    Dim variables As New List(Of Double)
                    For i = 0 To r
                        xs = Scaler.Scale(x(i), MinVal, MaxVal, 0.0, 1.0)
                        variables.Add(Math.Log(xs))
                    Next

                    If ReactorOperationMode = OperationMode.Adiabatic Then
                        variables.Add(T / 1000.0)
                    End If

                    Dim solver3 As New Optimization.NewtonSolver
                    solver3.MaxIterations = InternalLoopMaximumIterations
                    solver3.Tolerance = InternalLoopTolerance
                    solver3.EnableDamping = True

                    Dim esolv As IExternalNonLinearSystemSolver = Nothing
                    If FlowSheet.ExternalSolvers.ContainsKey(ExternalSolverID) Then
                        esolv = FlowSheet.ExternalSolvers(ExternalSolverID)
                    End If

                    errval = 0.0

                    Dim fval As Double()

                    If esolv IsNot Nothing Then
                        Dim iit As Integer = 0
                        newx = esolv.Solve(Function(x1)
                                               FlowSheet.CheckStatus()
                                               fval = FunctionValue2N(x1, False, IObj3)
                                               IObj3?.Paragraphs.Add(String.Format("[Iteration {0}] Absolute Sum of Squared Error Functions: {1}", iit, fval.AbsSqrSumY()))
                                               iit += 1
                                               Return fval
                                           End Function, Nothing, Nothing, variables.ToArray(),
                                                InternalLoopMaximumIterations, InternalLoopTolerance)
                    Else
                        Try
                            newx = solver3.Solve(Function(x1)
                                                     FlowSheet.CheckStatus()
                                                     fval = FunctionValue2N(x1, True, IObj3)
                                                     IObj3?.Paragraphs.Add(String.Format("[Iteration {0} - Ideal] Absolute Sum of Squared Error Functions: {1}", solver3.Iterations, fval.AbsSqrSumY()))
                                                     Return fval
                                                 End Function, variables.ToArray())
                        Catch ex As Exception
                            newx = variables.ToArray()
                        End Try
                        newx = solver3.Solve(Function(x1)
                                                 FlowSheet.CheckStatus()
                                                 fval = FunctionValue2N(x1, False, IObj3)
                                                 IObj3?.Paragraphs.Add(String.Format("[Iteration {0}] Absolute Sum of Squared Error Functions: {1}", solver3.Iterations, fval.AbsSqrSumY()))
                                                 Return fval
                                             End Function, newx)
                    End If

                    FlowSheet.CheckStatus()

                    errval = FunctionValue2N(newx, False, IObj3).AbsSqrSumY()

                    If ReactorOperationMode = OperationMode.Adiabatic Then
                        T = newx.Last() * 1000.0
                        Tab = T
                    End If

                    newx = newx.Select(Function(xi) Scaler.UnScale(Math.Exp(xi), MinVal, MaxVal, 0.0, 1.0)).ToArray

                    x = newx

                    IObj3?.Paragraphs.Add(String.Format("Updated Reaction Extents: {0}", newx.ToMathArrayString))

                    DRW?.AppendLine(String.Format("[Internal Iteration {0}] Error: {1}, Updated Reaction Extents: {2}", niter, errval, newx.ToArrayString()))

                    niter += 1

                    IObj3?.Close()

                    If errval > 0.999 * errprev Then stalledPasses += 1 Else stalledPasses = 0
                    errprev = errval

                Loop Until errval < InternalLoopTolerance Or niter >= InternalLoopMaximumIterations Or stalledPasses >= 3

            Catch ex As Exception

                If Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions Or
                    Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Solutions Or
                    Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions_2Pass Then

                    If estimate IsNot Nothing Then

                        newx = estimate.ReactionExtents
                        newx = newx.Select(Function(xe) Scaler.Scale(xe, MinVal, MaxVal, 0.0, 1.0)).ToArray()

                        FlowSheet.CheckStatus()

                        errval = FunctionValue2N(newx, False, Nothing).AbsSqrSumY()

                        If ReactorOperationMode = OperationMode.Adiabatic Then
                            T = estimate.Temperature2
                            Tab = T
                        End If

                    Else

                        Throw ex

                    End If

                End If

            End Try

            If niter >= InternalLoopMaximumIterations Then Throw New Exception(FlowSheet.GetTranslatedString("Nmeromximodeiteraesa3"))
            If stalledPasses >= 3 AndAlso errval >= InternalLoopTolerance Then Throw New Exception(FlowSheet.GetTranslatedString("Nmeromximodeiteraesa3"))

            penval = Math.Abs(ReturnPenaltyValue())

            DRW?.AppendLine(String.Format("[External Iteration {0}] Penalty Value: {1}", cnt, penval))

            If penval > ExternalLoopTolerance And ReactorOperationMode <> OperationMode.Adiabatic Then
                Throw New Exception(L10n.T("Solution led to negative mole fractions."))
            End If

            If ReactorOperationMode = OperationMode.Adiabatic Then
                REx = x.Take(r + 1).ToArray()
            Else
                REx = x
            End If

            IObj2?.SetCurrent

            i = 0
            For Each r As String In Me.Reactions

                'process reaction i

                rx = FlowSheet.Reactions(r)

                If rx.Tmax = 0 Then rx.Tmax = 2000

                If T >= rx.Tmin And T <= rx.Tmax Then
                    ReactionExtents(r) = REx(i)
                Else
                    ReactionExtents(r) = 0.0
                End If

                i += 1

            Next

            PreviousReactionExtents = New Dictionary(Of String, Double)(ReactionExtents)

            Dim DHr, Hp As Double

            DHr = 0.0

            i = 0
            Do
                'process reaction i
                rx = FlowSheet.Reactions(Me.Reactions(i))

                Dim id(rx.Components.Count - 1) As String
                Dim stcoef(rx.Components.Count - 1) As Double
                Dim bcidx As Integer = 0
                j = 0
                For Each sb As ReactionStoichBase In rx.Components.Values
                    id(j) = sb.CompName
                    stcoef(j) = sb.StoichCoeff
                    If sb.IsBaseReactant Then bcidx = j
                    j += 1
                Next

                'Heat released (or absorbed) (kJ/s = kW) (Ideal Gas)
                If rx.Components(rx.BaseReactant).StoichCoeff > 0 Then
                    DHr += -rx.ReactionHeat * Me.ReactionExtents(Me.Reactions(i)) * rx.Components(rx.BaseReactant).StoichCoeff / 1000.0
                Else
                    DHr += rx.ReactionHeat * Me.ReactionExtents(Me.Reactions(i)) * rx.Components(rx.BaseReactant).StoichCoeff / 1000.0
                End If

                i += 1
            Loop Until i = Me.Reactions.Count

            'Ideal Gas Reactants Enthalpy (kJ/kg * kg/s = kW)
            'Hid_r += 0 'ppr.RET_Hid(298.15, ims.Phases(0).Properties.temperature.GetValueOrDefault, PropertyPackages.Phase.Mixture) * ims.Phases(0).Properties.massflow.GetValueOrDefault

            ' comp. conversions
            For Each sb As Compound In ims.Phases(0).Compounds.Values
                If Me.ComponentConversions.ContainsKey(sb.Name) Then
                    Me.ComponentConversions(sb.Name) = -DN(sb.Name) / N0(sb.Name)
                End If
            Next

            'Check to see if are negative molar fractions.
            Dim sum1 As Double = 0
            For Each subst As Compound In tms.Phases(0).Compounds.Values
                If subst.MoleFraction.GetValueOrDefault < 0 Then
                    subst.MolarFlow = 0.0
                Else
                    sum1 += subst.MolarFlow.GetValueOrDefault
                End If
            Next
            For Each subst As Compound In tms.Phases(0).Compounds.Values
                subst.MoleFraction = subst.MolarFlow.GetValueOrDefault / sum1
            Next

            ims = tms.Clone
            ims.SetFlowsheet(tms.FlowSheet)

            IObj2?.SetCurrent

            Dim erfunc As Double = 0.0

            Select Case Me.ReactorOperationMode

                Case OperationMode.Adiabatic

                    ims.SpecType = StreamSpec.Temperature_and_Pressure

                    'Products Enthalpy (kJ/kg * kg/s = kW)

                    'Hp = (Hr0 + DHr) / ims.GetMassFlow()

                    'ims.SetMassEnthalpy(Hp + Qin / W0tot)

                    ims.Calculate()

                    'Heat (kW)

                    Me.DeltaQ = 0

                    OutletTemperature = T

                    Me.DeltaT = T - T0

                Case OperationMode.Isothermic

                    ims.SpecType = StreamSpec.Temperature_and_Pressure
                    ims.Calculate(True, True)

                    'Products Enthalpy (kJ/kg * kg/s = kW)
                    Hp = ims.Phases(0).Properties.enthalpy.GetValueOrDefault * ims.Phases(0).Properties.massflow.GetValueOrDefault

                    'Heat (kW)
                    Me.DeltaQ = Hp - Hr0 - DHr

                    Me.DeltaT = 0
                    CalcFinished = True

                Case OperationMode.OutletTemperature

                    Dim Tout As Double = Me.OutletTemperature

                    Me.DeltaT = Tout - T

                    ims.Phases(0).Properties.temperature = Tout

                    ims.SpecType = StreamSpec.Temperature_and_Pressure

                    ims.Calculate(True, True)

                    'Products Enthalpy (kJ/kg * kg/s = kW)
                    Hp = ims.Phases(0).Properties.enthalpy.GetValueOrDefault * ims.Phases(0).Properties.massflow.GetValueOrDefault

                    'Heat (kW)
                    Me.DeltaQ = Hp - Hr0 - DHr
                    CalcFinished = True

            End Select

            cnt += 1

            If cnt >= ExternalLoopMaximumIterations Then Throw New Exception(FlowSheet.GetTranslatedString("Nmeromximodeiteraesa3"))

            IObj2?.Paragraphs.Add(String.Format("Temperature Loop Enthalpy Error: {0}", erfunc))

            IObj2?.Close()

            DRW?.AppendLine(String.Format("[External Iteration {0}] Updated Temperature: {1}", cnt, T))

            DRW?.AppendLine(String.Format("[External Iteration {0}] Enthalpy Error: {1}", cnt, erfunc))

            If errval > InternalLoopTolerance Then
                Throw New Exception(L10n.T("Invalid solution"))
            End If

            'reevaluate function

            tms.Phases(0).Properties.temperature = T

            g1 = FunctionValue2G(REx)

            Me.FinalGibbsEnergy = g1

            IObj?.Paragraphs.Add(String.Format("Final Gibbs Energy: {0}", g1))

            DRW?.AppendLine()
            DRW?.AppendLine(String.Format("Final Gibbs Energy: {0}", g1))

            IObj?.Paragraphs.Add(String.Format("Final Reaction Extents: {0}", REx.ToMathArrayString()))

            DRW?.AppendLine(String.Format("Final Reaction Extents: {0}", REx.ToArrayString()))

            Dim W As Double = ims.Phases(0).Properties.massflow.GetValueOrDefault

            pp.CurrentMaterialStream = ims

            If dynamics Then
                AccumulationStream.Assign(ims)
                AccumulationStream.AssignProps(ims)
            End If

            IObj?.SetCurrent

            'do a flash calc (calculate final temperature/enthalpy)
            tmp = pp.CalculateEquilibrium2(FlashCalculationType.PressureTemperature, ims.Phases(0).Properties.pressure.GetValueOrDefault, ims.Phases(0).Properties.temperature.GetValueOrDefault, 0)

            'Return New Object() {xl, xv, T, P, H, S, 1, 1, Vx, Vy}
            Dim wv, Vx(ims.Phases(0).Compounds.Count - 1), Vy(ims.Phases(0).Compounds.Count - 1), Vwx(ims.Phases(0).Compounds.Count - 1), Vwy(ims.Phases(0).Compounds.Count - 1) As Double
            xl = tmp.GetLiquidPhase1MoleFraction
            xv = tmp.GetVaporPhaseMoleFraction
            wv = tmp.GetVaporPhaseMassFraction
            T = ims.Phases(0).Properties.temperature.GetValueOrDefault
            P = ims.Phases(0).Properties.pressure.GetValueOrDefault
            H = tmp.CalculatedEnthalpy
            S = tmp.CalculatedEntropy
            Vx = tmp.GetLiquidPhase1MoleFractions
            GetTotalLiquid(tmp, xl, Vx)
            Vy = tmp.GetVaporPhaseMoleFractions
            'an absent phase leaves its outlet empty, with the overall composition of the product
            If xl = 0.0# OrElse Vx.Sum() <= 0.0# Then Vx = ims.GetOverallComposition()
            If xv = 0.0# OrElse Vy.Sum() <= 0.0# Then Vy = ims.GetOverallComposition()

            Dim ids = ims.PropertyPackage.RET_VNAMES().ToList

            Dim ms As MaterialStream
            Dim cp As IConnectionPoint
            cp = Me.GraphicObject.InputConnectors(0)
            If cp.IsAttached Then
                ms = FlowSheet.SimulationObjects(cp.AttachedConnector.AttachedFrom.Name)
                Dim comp As BaseClasses.Compound
                For Each comp In ms.Phases(0).Compounds.Values
                    wtotalx += Vx(ids.IndexOf(comp.Name)) * comp.ConstantProperties.Molar_Weight
                    wtotaly += Vy(ids.IndexOf(comp.Name)) * comp.ConstantProperties.Molar_Weight
                Next
                For Each comp In ms.Phases(0).Compounds.Values
                    Vwx(ids.IndexOf(comp.Name)) = Vx(ids.IndexOf(comp.Name)) * comp.ConstantProperties.Molar_Weight / wtotalx
                    Vwy(ids.IndexOf(comp.Name)) = Vy(ids.IndexOf(comp.Name)) * comp.ConstantProperties.Molar_Weight / wtotaly
                Next
            End If

            OutletTemperature = T

            If SharedClasses.AI.ConvergenceAssistant.Manager IsNot Nothing Then
                If ReactorOperationMode = OperationMode.Adiabatic Then
                    DWSIM.SharedClasses.AI.ConvergenceAssistant.Manager?.StoreData(
                    New AI.ConvergenceAssistant.Classes.ConvergenceHelperTrainingData With {
                        .CompoundNames = N.Keys.ToArray(),
                        .Reactions = Me.Reactions.Select(Function(r) FlowSheet.Reactions(r)).ToList(),
                        .ModelName = pp.ComponentName,
                        .NumberOfCompounds = N.Count,
                        .Temperature = T0.ToString("F4", CultureInfo.InvariantCulture),
                        .Temperature2 = T.ToString("F4", CultureInfo.InvariantCulture),
                        .Pressure = P.ToString("F4", CultureInfo.InvariantCulture),
                        .MixtureMolarFlows = N0.Values.ToArray().ToString("F4"),
                        .MixtureMolarFlows2 = N.Values.ToArray().ToString("F4"),
                        .ReactionExtents = REx.ToArray().ToString("F4"),
                        .RequestType = Interfaces.ConvergenceHelperRequestType.EquilibriumReactorAdiabatic})
                Else
                    DWSIM.SharedClasses.AI.ConvergenceAssistant.Manager?.StoreData(
                      New AI.ConvergenceAssistant.Classes.ConvergenceHelperTrainingData With {
                        .CompoundNames = N.Keys.ToArray(),
                        .Reactions = Me.Reactions.Select(Function(r) FlowSheet.Reactions(r)).ToList(),
                        .ModelName = pp.ComponentName,
                        .NumberOfCompounds = N.Count,
                        .Temperature = T0.ToString("F4", CultureInfo.InvariantCulture),
                        .Temperature2 = T.ToString("F4", CultureInfo.InvariantCulture),
                        .Pressure = P.ToString("F4", CultureInfo.InvariantCulture),
                        .MixtureMolarFlows = N0.Values.ToArray().ToString("F4"),
                        .MixtureMolarFlows2 = N.Values.ToArray().ToString("F4"),
                        .ReactionExtents = REx.ToArray().ToString("F4"),
                        .RequestType = Interfaces.ConvergenceHelperRequestType.EquilibriumReactorIsothermic})
                End If
            End If

            Dim Hv As Double

            cp = Me.GraphicObject.OutputConnectors(0)
            If cp.IsAttached Then
                ms = FlowSheet.SimulationObjects(cp.AttachedConnector.AttachedTo.Name)
                With ms
                    .ClearAllProps()
                    .DefinedFlow = FlowSpec.Mass
                    .SpecType = StreamSpec.Temperature_and_Pressure
                    .Phases(0).Properties.temperature = T
                    .Phases(0).Properties.pressure = P
                    Dim comp As BaseClasses.Compound
                    For Each comp In .Phases(0).Compounds.Values
                        comp.MoleFraction = Vy(ids.IndexOf(comp.Name))
                        comp.MassFraction = Vwy(ids.IndexOf(comp.Name))
                    Next
                    For Each comp In .Phases(2).Compounds.Values
                        comp.MoleFraction = Vy(ids.IndexOf(comp.Name))
                        comp.MassFraction = Vwy(ids.IndexOf(comp.Name))
                    Next
                    .PropertyPackage.CurrentMaterialStream = ms
                    Hv = .PropertyPackage.DW_CalcEnthalpy(ms.GetOverallComposition(), T, P, PropertyPackages.State.Vapor)
                    .Phases(0).Properties.enthalpy = Hv
                    .Phases(0).Properties.massflow = W * wv
                End With

                DRW?.AppendLine()
                DRW?.AppendLine("Outlet Vapor Material Stream: " + ms.ToString())
                DRW?.AppendLine()

            End If

            cp = Me.GraphicObject.OutputConnectors(1)
            If cp.IsAttached Then
                ms = FlowSheet.SimulationObjects(cp.AttachedConnector.AttachedTo.Name)
                With ms
                    .ClearAllProps()
                    .DefinedFlow = FlowSpec.Mass
                    .SpecType = StreamSpec.Temperature_and_Pressure
                    .Phases(0).Properties.temperature = T
                    .Phases(0).Properties.pressure = P
                    Dim comp As BaseClasses.Compound
                    For Each comp In .Phases(0).Compounds.Values
                        comp.MoleFraction = Vx(ids.IndexOf(comp.Name))
                        comp.MassFraction = Vwx(ids.IndexOf(comp.Name))
                    Next
                    For Each comp In .Phases(3).Compounds.Values
                        comp.MoleFraction = Vx(ids.IndexOf(comp.Name))
                        comp.MassFraction = Vwx(ids.IndexOf(comp.Name))
                    Next
                    .Phases(0).Properties.enthalpy = If(wv < 1.0#, (H - Hv * wv) / (1 - wv), H)
                    .Phases(0).Properties.massflow = W * (1 - wv)
                End With

                DRW?.AppendLine()
                DRW?.AppendLine("Outlet Liquid Material Stream: " + ms.ToString())
                DRW?.AppendLine()

            End If

            'energy stream - update energy flow value (kW); in the adiabatic mode it is a heat input and stays
            If ReactorOperationMode <> OperationMode.Adiabatic AndAlso GetInletEnergyStream(1) IsNot Nothing Then
                With GetInletEnergyStream(1)
                    .EnergyFlow = Me.DeltaQ.GetValueOrDefault
                    .GraphicObject.Calculated = True
                    DRW?.AppendLine()
                    DRW?.AppendLine(String.Format("Energy Stream: {0} kW", .EnergyFlow))
                    DRW?.AppendLine()
                End With
                WrittenEnergyFlow = Me.DeltaQ.GetValueOrDefault
            End If

            StoreDebugReport(DRW)

            IObj?.Close()

        End Sub

        ''' <summary>Solves the equilibrium reactions using a successive-relaxation approach, processing reactions one at a time.</summary>
        Public Sub Calculate_Relaxation(Optional ByVal args As Object = Nothing)

            Dim dynamics As Boolean = False

            If args IsNot Nothing Then dynamics = args

            Qin = 0.0

            'energy stream
            Qin = InletHeatInput()

            Dim DRW = GetDebugWriter()

            Dim IObj As InspectorItem = Host.GetNewInspectorItem()

            Host.CheckAndAdd(IObj, "", "Calculate", If(GraphicObject IsNot Nothing, GraphicObject.Tag, "Temporary Object") & " (" & GetDisplayName() & ")", GetDisplayName() & " Calculation Routine", True)

            IObj?.SetCurrent

            IObj?.Paragraphs.Add("The calculation of chemical equilibrium at specified temperature and pressure is in many ways similar to the calculation of phase equilibrium. In both cases the equilibrium state corresponds to a global minimum of the Gibbs energy subject to a set of material balance constraints.")

            IObj?.Paragraphs.Add("For the phase equilibrium calculation these constraints represent component material balances, and they are usually eliminated explicitly by calculating the molar component amounts in one of the equilibrium phases from that in the other. A similar procedure can be used to convert the chemical equilibrium calculation to an unconstrained optimization problem, through the use of the 'reaction extents' formulation which ensures automatic satisfaction of all material balance constraints.")

            IObj?.Paragraphs.Add("<h3>Chemical reaction equilibrium</h3>")

            IObj?.Paragraphs.Add("In phase equilibrium calculations for a given feed at specified temperature and pressure a material balance must be satisfied for each component in the mixture, the total amount in the combined product phases being identical to that in the feed. When chemical reactions occur, additional degrees of freedom are available, resulting in a set of material balance constraints, which is smaller than the number of components in the mixture.")

            IObj?.Paragraphs.Add("The mixture composition at chemical equilibrium at constant T and p satisfies the condition of minimum Gibbs energy,")

            IObj?.Paragraphs.Add("<m>\min G = \min \sum\limits_{i=1}^{C}{n_i\mu _i} </m>")

            IObj?.Paragraphs.Add("subject to a set of M < C material balance constraints. In addition we must require that")

            IObj?.Paragraphs.Add("<m>n_i \geq 0, i=1,2,...,C</m>")

            IObj?.Paragraphs.Add("The material balance constraints can be formulated in different ways, and the most important formulations are outlined below. To illustrate the concepts, we shall consider a specific example, the combustion of a mixture of 1 mole propane (C3H8) and 5 moles oxygen (02), at 2200 K, 4.0 MPa. Under these conditions the reaction mixture is assumed to contain the following species (components) at equilibrium: C02 (1), CO (2), H20 (3), 02 (4), H2 (5), O (6), H (7) and OH (8).")

            IObj?.Paragraphs.Add("Independent chemical reactions and reaction extents ")

            IObj?.Paragraphs.Add("One approach eliminates the material balance constraints by formulating a complete set of independent chemical reactions between the mixture components. In our example, the following reactions could be chosen:")

            IObj?.Paragraphs.Add("2CO2 <--> 2CO + O2")
            IObj?.Paragraphs.Add("2H2O <--> 2H2 + O2")
            IObj?.Paragraphs.Add("H2 <--> 2H")
            IObj?.Paragraphs.Add("O2 <--> 2O")
            IObj?.Paragraphs.Add("H2 + O2 <--> 2OH")

            IObj?.Paragraphs.Add("Each reaction is characterized by a stoichiometric vector, <mi>\nu</mi>, where the i'th element of the vector represents the stoichiometric coefficient of component i in the reaction, with a negative sign for components on the left hand side and positive on the right hand side. Thus,")

            IObj?.Paragraphs.Add("<m>\nu_1=(-2,2,0,1,0,0,0,0)^T</m>")

            IObj?.Paragraphs.Add("The chosen set of chemical reactions must have linearly independent stoichiometric vectors, i.e., none of the reactions may be linear combinations of other reactions. If e.g. the reaction")

            IObj?.Paragraphs.Add("C02 + H2 <-->	CO + H2O")

            IObj?.Paragraphs.Add("was chosen a candidate for a potential 6th reaction, its stoichiometric vector")

            IObj?.Paragraphs.Add("<m>\nu_6=(-1,1,1,0,-1,0,0,0)^T</m>")

            IObj?.Paragraphs.Add("shows that the choice is illegal, since <mi>\nu_6=1/2(\nu_1-\nu_2)</mi>.")

            IObj?.Paragraphs.Add("The R (here, R = 5) stoichiometric vectors are combined into an C x R matrix E, given by")

            IObj?.Paragraphs.Add("<m>\mathbf{E}=(\nu_1,\nu_2,...,\nu_R)</m>")

            IObj?.Paragraphs.Add("A test for linear independence of the stoichiometric vectors is that the matrix E must be of rank R. Given an initial composition vector <mi>\nu_0</mi> consistent with the overall feed composition, the vector of moles n can be written in the general form")

            IObj?.Paragraphs.Add("<m>\mathbf{n}=\mathbf{n_0}+\sum\limits_{k=1}^{R}{\nu_k\zeta_k} </m>")

            IObj?.Paragraphs.Add("or")

            IObj?.Paragraphs.Add("<m>\mathbf{n}=\mathbf{n_0}+\mathbf{E}\zeta</m>")

            IObj?.Paragraphs.Add("where <mi>\zeta_k</mi> is called the extent of the k'th reaction.")

            IObj?.Paragraphs.Add("The composition vector no can be chosen as the feed composition, if all components present in the feed are also found in the equilibrium mixture. For the present example, the equilibrium concentration of propane is likely to be extremely small (below 10-30) and propane is therefore not included in the vector of possible product components. Some consistent choices of no are")

            IObj?.Paragraphs.Add("<m>\mathbf{n_0}=(3,0,4,0,0,0,0,0)^T</m>")

            IObj?.Paragraphs.Add("(3 moles C02, 4 moles H20) or")

            IObj?.Paragraphs.Add("<m>\mathbf{n_0}=(0,3,0,3.5,4,0,0,0)^T</m>")

            IObj?.Paragraphs.Add("(3 moles CO, 3.5 moles 02, 4 moles H2). An alternative possibility is of course to introduce C3H8 as an additional component in the reaction mixture, together with a reaction involving propane, e.g.")

            IObj?.Paragraphs.Add("C3H8 +502 <--> 3C02 + 4H20")

            IObj?.Paragraphs.Add("in which case the feed composition is chosen as the no-vector.")

            IObj?.Paragraphs.Add("The substitution of the mole vector enables us to formulate the equilibrium calculation in terms of the R independent variable <mi>\zeta _k</mi>, i.e.,")

            IObj?.Paragraphs.Add("<m>\min G=\min G(\mathbf{n}(\zeta _k))</m>")

            IObj?.Paragraphs.Add("At equilibrium the derivatives of G with respect to the reaction extents must equal zero")

            IObj?.Paragraphs.Add("<m>\frac{\partial G}{\partial \zeta_k}=\sum\limits_{i=1}^{C}{\frac{\partial G}{\partial n_i}\frac{\partial n_i}{\partial \zeta_k}}=\sum\limits_{i=1}^{C}{\mu_iE_{i,k}}=0,\space k=1,2,...,R</m>")

            IObj?.Paragraphs.Add("Any suitable procedure can be used for G, and the approach based on reaction extents can be used without essential differences for ideal as well as for non-ideal mixtures.")

            IObj?.Paragraphs.Add("The reaction extent approach is best suited for problems where the number of independent reactions is small, or where the mixture is highly nonideal.")

            IObj?.Paragraphs.Add("<h2>DWSIM Procedure</h2>")

            IObj?.Paragraphs.Add("DWSIM uses an inner loop to converge the reaction extents using information about the equilibrium constant for each reaction,")

            IObj?.Paragraphs.Add("<m>\ln K = \prod{basis^\nu}</m>")

            IObj?.Paragraphs.Add("where K is the equilibrium constant, 'basis' is the reaction basis for each reaction compound (i.e. activity, fugacity, partial pressure, etc.), and <mi>\nu</mi> is the stoichiometric coefficient.")

            IObj?.Paragraphs.Add("<h2>Calculated Parameters</h2>")

            Dim i, j As Integer

            If Me.Conversions Is Nothing Then Me.m_conversions = New Dictionary(Of String, Double)
            If Me.ReactionExtents Is Nothing Then Me.ReactionExtents = New Dictionary(Of String, Double)
            If Me.ComponentConversions Is Nothing Then Me.m_componentconversions = New Dictionary(Of String, Double)

            Me.Validate()

            Me.Reactions.Clear()
            Me.ReactionExtents.Clear()
            Me.Conversions.Clear()
            Me.ComponentConversions.Clear()
            Me.DeltaQ = 0.0#
            Me.DeltaT = 0.0#

            Dim rx As Reaction
            Dim ims As MaterialStream

            If dynamics Then
                ims = AccumulationStream.Clone()
            Else
                ims = GetInletMaterialStream(0).Clone()
            End If

            Dim pp As PropertyPackages.PropertyPackage = Me.PropertyPackage
            Dim ppr As New PropertyPackages.RaoultPropertyPackage()

            DRW?.AppendLine(String.Format("Calculation Mode: {0}", ReactorOperationMode))
            DRW?.AppendLine(String.Format("Defined Outlet Temperature: {0} K", OutletTemperature))
            DRW?.AppendLine(String.Format("Defined Pressure Drop: {0} Pa", DeltaP.GetValueOrDefault()))
            DRW?.AppendLine()

            DRW?.AppendLine("Inlet Material Stream: " + GetInletMaterialStream(0).ToString())
            DRW?.AppendLine()

            ims.SetFlowsheet(Me.FlowSheet)
            ims.SetPropertyPackage(PropertyPackage)

            For Each comp In ims.Phases(0).Compounds.Values
                If comp.ConstantProperties.IG_Enthalpy_of_Formation_25C = 0.0 And comp.ConstantProperties.OriginalDB <> "ChemSep" Then
                    If FlowSheet IsNot Nothing Then
                        FlowSheet.ShowMessage(L10n.T("Enthalpy of Formation data for compound '{0}' is missing or equal to 0, may impact equilibrium/composition calculations.", comp.Name), IFlowsheet.MessageType.Warning)
                    End If
                End If
                If comp.ConstantProperties.IG_Gibbs_Energy_of_Formation_25C = 0.0 And comp.ConstantProperties.OriginalDB <> "ChemSep" Then
                    If FlowSheet IsNot Nothing Then
                        FlowSheet.ShowMessage(L10n.T("Gibbs Energy of Formation data for compound '{0}' is missing or equal to 0, may impact equilibrium/composition calculations.", comp.Name), IFlowsheet.MessageType.Warning)
                    End If
                End If
            Next

            'Reactants Enthalpy (kJ/kg * kg/s = kW) (ISOTHERMIC)

            Hr0 = ims.Phases(0).Properties.enthalpy.GetValueOrDefault * ims.Phases(0).Properties.massflow.GetValueOrDefault

            Dim tmp As IFlashCalculationResult

            'Copy results to upstream MS

            Dim xl, xv, H, S, wtotalx, wtotaly As Double
            pp.CurrentMaterialStream = ims

            T0 = ims.Phases(0).Properties.temperature.GetValueOrDefault
            ims.Phases(0).Properties.pressure -= DeltaP.GetValueOrDefault
            P = ims.Phases(0).Properties.pressure.GetValueOrDefault
            P0 = 101325

            Select Case Me.ReactorOperationMode
                Case OperationMode.Adiabatic
                    If OutletTemperatureIsEstimate AndAlso OutletTemperature > 0.0 Then
                        T = OutletTemperature
                        OutletTemperatureIsEstimate = False
                    ElseIf Tab.HasValue Then
                        T = Tab.Value
                    ElseIf OutletTemperature > 0.0 Then
                        T = OutletTemperature
                    Else
                        T = T0
                    End If
                Case OperationMode.Isothermic
                    T = T0
                Case OperationMode.OutletTemperature
                    T = OutletTemperature
            End Select

            'check active reactions (equilibrium only) in the reaction set

            For Each rxnsb As ReactionSetBase In FlowSheet.ReactionSets(Me.ReactionSetID).Reactions.Values
                If FlowSheet.Reactions(rxnsb.ReactionID).ReactionType = ReactionType.Equilibrium And rxnsb.IsActive Then
                    Me.Reactions.Add(rxnsb.ReactionID)
                    Me.ReactionExtents.Add(rxnsb.ReactionID, 0)
                End If
            Next

            pp.CurrentMaterialStream = ims
            ppr.CurrentMaterialStream = ims

            'initial estimates for reaction extents

            tms = ims.Clone()
            tms.SetFlowsheet(ims.FlowSheet)

            Me.ComponentConversions.Clear()
            Me.ComponentIDs = New List(Of String)

            'r: number of reactions
            'c: number of components
            'i,j: iterators

            i = 0
            For Each rxid As String In Me.Reactions
                rx = FlowSheet.Reactions(rxid)
                If Not rx.Components.ContainsKey(rx.BaseReactant) Then
                    Throw New Exception(L10n.T("A base reactant isn't defined for reaction '{0}'.", rx.Name))
                End If
                j = 0
                For Each comp As ReactionStoichBase In rx.Components.Values
                    If Not Me.ComponentIDs.Contains(comp.CompName) Then
                        Me.ComponentIDs.Add(comp.CompName)
                        Me.ComponentConversions.Add(comp.CompName, 0)
                    End If
                    j += 1
                Next
                i += 1
            Next

            r = Me.Reactions.Count - 1
            c = Me.ComponentIDs.Count - 1

            ReDim E(c, r)

            'E: matrix of stoichometric coefficients

            i = 0
            For Each rxid As String In Me.Reactions
                rx = FlowSheet.Reactions(rxid)
                j = 0
                For Each cname As String In Me.ComponentIDs
                    If rx.Components.ContainsKey(cname) Then
                        E(j, i) = rx.Components(cname).StoichCoeff
                    Else
                        E(j, i) = 0.0
                    End If
                    j += 1
                Next
                i += 1
            Next

            Dim fm0(c), N0tot, W0tot, wm0 As Double

            N0.Clear()
            DN.Clear()
            N.Clear()

            For Each cname As String In Me.ComponentIDs
                N0.Add(cname, ims.Phases(0).Compounds(cname).MolarFlow.GetValueOrDefault)
                DN.Add(cname, 0)
                N.Add(cname, ims.Phases(0).Compounds(cname).MolarFlow.GetValueOrDefault)
                wm0 += ims.Phases(0).Compounds(cname).MassFlow.GetValueOrDefault
            Next

            N0.Values.CopyTo(fm0, 0)

            N0tot = ims.Phases(0).Properties.molarflow.GetValueOrDefault
            W0tot = ims.Phases(0).Properties.massflow.GetValueOrDefault

            Ninerts = N0tot - Sum(fm0)
            Winerts = W0tot - wm0

            Dim lbound(Me.ReactionExtents.Count - 1) As Double
            Dim ubound(Me.ReactionExtents.Count - 1) As Double

            Dim bounds As New List(Of Double)

            i = 0
            For Each rxid As String In Me.Reactions
                rx = FlowSheet.Reactions(rxid)
                For Each comp As ReactionStoichBase In rx.Components.Values
                    bounds.Add(Math.Abs(N0(comp.CompName) / comp.StoichCoeff))
                Next
                i += 1
            Next

            i = 0
            For Each rxid As String In Me.Reactions
                lbound(i) = -bounds.Max
                ubound(i) = bounds.Max
                i += 1
            Next

            Dim m As Integer = 0

            Dim REx(r), REx0(r) As Double

            If (UsePreviousSolution Or dynamics) And PreviousReactionExtents.Count > 0 Then
                REx = PreviousReactionExtents.Values.ToArray()
                REx0 = PreviousReactionExtents.Values.ToArray()
            End If

            IObj?.Paragraphs.Add(String.Format("Initial Estimates for Reaction Extents: {0}", REx.ToMathArrayString))

            Dim g0, g1 As Double

            Dim RExNR(REx.Length - 1) As Double

            IObj?.SetCurrent

            g0 = FunctionValue2G(RExNR)

            IObj?.SetCurrent

            IObj?.Paragraphs.Add(String.Format("Initial Gibbs Energy: {0}", g0))

            DRW?.AppendLine()
            DRW?.AppendLine(String.Format("Initial Gibbs Energy: {0}", g0))
            DRW?.AppendLine(String.Format("Initial Estimate for Reaction Extents: {0}", REx.ToArrayString()))
            DRW?.AppendLine()

            Me.InitialGibbsEnergy = g0

            MinVal = Math.Min(lbound.Min, REx.Min)
            MaxVal = Math.Max(ubound.Max, REx.Max)

            Dim CalcFinished As Boolean = False

            Dim TLast As Double = T0 'remember T for iteration loops
            Dim cnt As Integer = 0

            Dim errval, penval As Double

            rv = Reactions.Where(Function(rx0) FlowSheet.Reactions(rx0).ReactionPhase = PhaseName.Vapor).Count
            rl = Reactions.Where(Function(rx0) FlowSheet.Reactions(rx0).ReactionPhase = PhaseName.Liquid).Count

            Dim efunc As Func(Of Double, Double) =
                Function(Tx)

                    T = Tx

                    Dim x(r), newx(r) As Double

                    Dim niter As Integer

                    If ReactorOperationMode = OperationMode.Adiabatic Then

                        tms = ims.Clone()
                        tms.SetFlowsheet(ims.FlowSheet)

                        N0.Clear()
                        DN.Clear()
                        N.Clear()

                        For Each cname As String In Me.ComponentIDs
                            N0.Add(cname, ims.Phases(0).Compounds(cname).MolarFlow.GetValueOrDefault)
                            DN.Add(cname, 0)
                            N.Add(cname, ims.Phases(0).Compounds(cname).MolarFlow.GetValueOrDefault)
                        Next

                        For i = 0 To r
                            x(i) = 0.0
                        Next

                    Else

                        x = REx

                    End If

                    DRW?.AppendLine(String.Format("[External Iteration {0}] Temperature Estimate: {1} K", cnt, T))

                    Dim IObj2 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                    Inspector.Host.CheckAndAdd(IObj2, "", "Calculate", "Equilibrium Reactor Convergence Temperature Loop Iteration #" & cnt, "", True)

                    niter = 0
                    NoPenVal = False

                    Dim dnrlxsum As Double = 0.0
                    Dim N0RLX0, DN0RLX As New Dictionary(Of String, Double)

                    DN0RLX.Clear()
                    For Each cname As String In Me.ComponentIDs
                        DN0RLX.Add(cname, 0.0)
                    Next

                    Do

                        IObj2?.SetCurrent

                        Dim IObj3 As InspectorItem = Host.GetNewInspectorItem()

                        Inspector.Host.CheckAndAdd(IObj3, "", "Calculate", "Equilibrium Reactor Reaction Extents Convergence Loop Iteration #" & niter, "", True)

                        IObj3?.SetCurrent

                        IObj3?.Paragraphs.Add(String.Format("Tentative Reaction Extents: {0}", x.ToMathArrayString()))

                        DRW?.AppendLine(String.Format("[Internal Iteration {0}] Tentative Reaction Extents: {1}", niter, x.ToArrayString()))

                        N0RLX.Clear()
                        N0RLX0.Clear()
                        For Each cname As String In Me.ComponentIDs
                            N0RLX.Add(cname, tms.Phases(0).Compounds(cname).MolarFlow.GetValueOrDefault)
                            N0RLX0.Add(cname, N0RLX(cname))
                        Next

                        For i = 0 To r
                            If x(i) = 0.0 Then x(i) = 1.0E-20
                        Next

                        For j = 0 To r

                            newx(j) = MathOps.MathEx.Optimization.NewtonSolver.FindRoots(
                                Function(xr)
                                    Dim fval = FunctionValueRLX(xr(0), j, IObj3)
                                    Return New Double() {fval}
                                End Function, New Double() {0}, 100, InternalLoopTolerance)(0)

                            N0RLX.Clear()
                            For Each cname As String In Me.ComponentIDs
                                N0RLX.Add(cname, tms.Phases(0).Compounds(cname).MolarFlow.GetValueOrDefault)
                            Next

                        Next

                        For Each cname As String In Me.ComponentIDs
                            DN0RLX(cname) = N0RLX0(cname) - N0RLX(cname)
                        Next

                        errval = DN0RLX.Values.ToArray().AbsSqrSumY()

                        FlowSheet.CheckStatus()

                        IObj3?.Paragraphs.Add(String.Format("Updated Reaction Extents: {0}", newx.ToMathArrayString))

                        DRW?.AppendLine(String.Format("[Internal Iteration {0}] Error: {1}, Updated Reaction Extents: {2}", niter, errval, newx.ToArrayString()))

                        niter += 1

                        IObj3?.Close()

                    Loop Until errval < InternalLoopTolerance * 100 Or niter >= InternalLoopMaximumIterations

                    If niter >= InternalLoopMaximumIterations Then Throw New Exception(FlowSheet.GetTranslatedString("Nmeromximodeiteraesa3"))

                    penval = Math.Abs(ReturnPenaltyValue())

                    DRW?.AppendLine(String.Format("[External Iteration {0}] Penalty Value: {1}", cnt, penval))

                    DN.Clear()
                    N.Clear()
                    For Each cname As String In Me.ComponentIDs
                        N(cname) = tms.Phases(0).Compounds(cname).MolarFlow.GetValueOrDefault
                        DN.Add(cname, N(cname) - N0(cname))
                    Next

                    i = 0
                    For Each rxid As String In Me.Reactions
                        rx = FlowSheet.Reactions(rxid)
                        x(i) = (N(rx.BaseReactant) - N0(rx.BaseReactant)) / rx.Components(rx.BaseReactant).StoichCoeff
                        i += 1
                    Next

                    REx = x

                    IObj2?.SetCurrent

                    i = 0
                    For Each r As String In Me.Reactions

                        'process reaction i

                        rx = FlowSheet.Reactions(r)

                        If rx.Tmax = 0 Then rx.Tmax = 2000

                        If T >= rx.Tmin And T <= rx.Tmax Then
                            ReactionExtents(r) = REx(i)
                        Else
                            ReactionExtents(r) = 0.0
                        End If

                        i += 1

                    Next

                    PreviousReactionExtents = New Dictionary(Of String, Double)(ReactionExtents)

                    Dim DHr, Hp As Double

                    DHr = 0.0

                    'reaction heat

                    For Each sb As Compound In ims.Phases(0).Compounds.Values
                        If N0.ContainsKey(sb.Name) Then
                            DHr += sb.ConstantProperties.IG_Enthalpy_of_Formation_25C * sb.ConstantProperties.Molar_Weight * DN(sb.Name) / 1000.0
                        End If
                    Next

                    'Ideal Gas Reactants Enthalpy (kJ/kg * kg/s = kW)
                    'Hid_r += 0 'ppr.RET_Hid(298.15, ims.Phases(0).Properties.temperature.GetValueOrDefault, PropertyPackages.Phase.Mixture) * ims.Phases(0).Properties.massflow.GetValueOrDefault

                    ' comp. conversions
                    For Each sb As Compound In ims.Phases(0).Compounds.Values
                        If Me.ComponentConversions.ContainsKey(sb.Name) Then
                            Me.ComponentConversions(sb.Name) = -(N(sb.Name) - N0(sb.Name)) / N0(sb.Name)
                        End If
                    Next

                    'Check to see if are negative molar fractions.
                    Dim sum1 As Double = 0
                    For Each subst As Compound In tms.Phases(0).Compounds.Values
                        If subst.MoleFraction.GetValueOrDefault < 0 Then
                            subst.MolarFlow = 0.0
                        Else
                            sum1 += subst.MolarFlow.GetValueOrDefault
                        End If
                    Next
                    For Each subst As Compound In tms.Phases(0).Compounds.Values
                        subst.MoleFraction = subst.MolarFlow.GetValueOrDefault / sum1
                    Next

                    ims = tms.Clone
                    ims.SetFlowsheet(tms.FlowSheet)

                    IObj2?.SetCurrent

                    Dim erfunc As Double = 0.0

                    Select Case Me.ReactorOperationMode

                        Case OperationMode.Adiabatic

                            ims.SpecType = StreamSpec.Pressure_and_Enthalpy

                            'Products Enthalpy (kJ/kg * kg/s = kW)

                            Hp = (Hr0 + DHr) / ims.GetMassFlow()

                            ims.SetMassEnthalpy(Hp + Qin / W0tot)

                            ims.Calculate()

                            'Heat (kW)

                            Me.DeltaQ = 0

                            OutletTemperature = T

                            T = (T * 0.9 + ims.GetTemperature() * 0.1)

                            erfunc = Math.Abs(OutletTemperature - T)

                            Me.DeltaT = T - T0

                        Case OperationMode.Isothermic

                            ims.SpecType = StreamSpec.Temperature_and_Pressure
                            ims.Calculate(True, True)

                            'Products Enthalpy (kJ/kg * kg/s = kW)
                            Hp = ims.Phases(0).Properties.enthalpy.GetValueOrDefault * ims.Phases(0).Properties.massflow.GetValueOrDefault

                            'Heat (kW)
                            Me.DeltaQ = Hp - Hr0 - DHr

                            Me.DeltaT = 0
                            CalcFinished = True

                        Case OperationMode.OutletTemperature

                            Dim Tout As Double = Me.OutletTemperature

                            Me.DeltaT = Tout - T

                            ims.Phases(0).Properties.temperature = Tout

                            ims.SpecType = StreamSpec.Temperature_and_Pressure

                            ims.Calculate(True, True)

                            'Products Enthalpy (kJ/kg * kg/s = kW)
                            Hp = ims.Phases(0).Properties.enthalpy.GetValueOrDefault * ims.Phases(0).Properties.massflow.GetValueOrDefault

                            'Heat (kW)
                            Me.DeltaQ = Hp - Hr0 - DHr
                            CalcFinished = True

                    End Select

                    cnt += 1

                    If cnt >= ExternalLoopMaximumIterations Then Throw New Exception(FlowSheet.GetTranslatedString("Nmeromximodeiteraesa3"))

                    IObj2?.Paragraphs.Add(String.Format("Temperature Loop Enthalpy Error: {0}", erfunc))

                    IObj2?.Close()

                    DRW?.AppendLine(String.Format("[External Iteration {0}] Updated Temperature: {1}", cnt, T))

                    DRW?.AppendLine(String.Format("[External Iteration {0}] Enthalpy Error: {1}", cnt, erfunc))

                    Return erfunc

                End Function

            If ReactorOperationMode = OperationMode.Adiabatic Then
                Dim adberror As Double
                Do
                    adberror = efunc.Invoke(T)
                Loop Until adberror <= 0.1
                If penval > 0.01 Then
                    Dim keys = PreviousReactionExtents.Keys.ToArray()
                    i = 0
                    For Each key In keys
                        PreviousReactionExtents(key) = REx0(i)
                        ReactionExtents(key) = REx0(i)
                        i += 1
                    Next
                    Throw New Exception(L10n.T("Solution led to negative mole fractions."))
                End If
            Else
                efunc.Invoke(T)
            End If

            'reevaluate function

            tms.Phases(0).Properties.temperature = T

            g1 = FunctionValue2G()

            Me.FinalGibbsEnergy = g1

            IObj?.Paragraphs.Add(String.Format("Final Gibbs Energy: {0}", g1))

            DRW?.AppendLine()
            DRW?.AppendLine(String.Format("Final Gibbs Energy: {0}", g1))

            IObj?.Paragraphs.Add(String.Format("Final Reaction Extents: {0}", REx.ToMathArrayString()))

            DRW?.AppendLine(String.Format("Final Reaction Extents: {0}", REx.ToArrayString()))

            Dim W As Double = ims.Phases(0).Properties.massflow.GetValueOrDefault

            pp.CurrentMaterialStream = ims

            If dynamics Then
                AccumulationStream.Assign(ims)
                AccumulationStream.AssignProps(ims)
            End If

            IObj?.SetCurrent

            'do a flash calc (calculate final temperature/enthalpy)
            tmp = pp.CalculateEquilibrium2(FlashCalculationType.PressureTemperature, ims.Phases(0).Properties.pressure.GetValueOrDefault, ims.Phases(0).Properties.temperature.GetValueOrDefault, 0)

            'Return New Object() {xl, xv, T, P, H, S, 1, 1, Vx, Vy}
            Dim wv, Vx(ims.Phases(0).Compounds.Count - 1), Vy(ims.Phases(0).Compounds.Count - 1), Vwx(ims.Phases(0).Compounds.Count - 1), Vwy(ims.Phases(0).Compounds.Count - 1) As Double
            xl = tmp.GetLiquidPhase1MoleFraction
            xv = tmp.GetVaporPhaseMoleFraction
            wv = tmp.GetVaporPhaseMassFraction
            T = ims.Phases(0).Properties.temperature.GetValueOrDefault
            P = ims.Phases(0).Properties.pressure.GetValueOrDefault
            H = tmp.CalculatedEnthalpy
            S = tmp.CalculatedEntropy
            Vx = tmp.GetLiquidPhase1MoleFractions
            GetTotalLiquid(tmp, xl, Vx)
            Vy = tmp.GetVaporPhaseMoleFractions
            'an absent phase leaves its outlet empty, with the overall composition of the product
            If xl = 0.0# OrElse Vx.Sum() <= 0.0# Then Vx = ims.GetOverallComposition()
            If xv = 0.0# OrElse Vy.Sum() <= 0.0# Then Vy = ims.GetOverallComposition()

            Dim ids = ims.PropertyPackage.RET_VNAMES().ToList

            Dim ms As MaterialStream
            Dim cp As IConnectionPoint
            cp = Me.GraphicObject.InputConnectors(0)
            If cp.IsAttached Then
                ms = FlowSheet.SimulationObjects(cp.AttachedConnector.AttachedFrom.Name)
                Dim comp As BaseClasses.Compound
                For Each comp In ms.Phases(0).Compounds.Values
                    wtotalx += Vx(ids.IndexOf(comp.Name)) * comp.ConstantProperties.Molar_Weight
                    wtotaly += Vy(ids.IndexOf(comp.Name)) * comp.ConstantProperties.Molar_Weight
                Next
                For Each comp In ms.Phases(0).Compounds.Values
                    Vwx(ids.IndexOf(comp.Name)) = Vx(ids.IndexOf(comp.Name)) * comp.ConstantProperties.Molar_Weight / wtotalx
                    Vwy(ids.IndexOf(comp.Name)) = Vy(ids.IndexOf(comp.Name)) * comp.ConstantProperties.Molar_Weight / wtotaly
                Next
            End If

            OutletTemperature = T

            Dim Hv As Double

            cp = Me.GraphicObject.OutputConnectors(0)
            If cp.IsAttached Then
                ms = FlowSheet.SimulationObjects(cp.AttachedConnector.AttachedTo.Name)
                With ms
                    .ClearAllProps()
                    .SpecType = StreamSpec.Temperature_and_Pressure
                    .Phases(0).Properties.temperature = T
                    .Phases(0).Properties.pressure = P
                    Dim comp As BaseClasses.Compound
                    For Each comp In .Phases(0).Compounds.Values
                        comp.MoleFraction = Vy(ids.IndexOf(comp.Name))
                        comp.MassFraction = Vwy(ids.IndexOf(comp.Name))
                    Next
                    For Each comp In .Phases(2).Compounds.Values
                        comp.MoleFraction = Vy(ids.IndexOf(comp.Name))
                        comp.MassFraction = Vwy(ids.IndexOf(comp.Name))
                    Next
                    .PropertyPackage.CurrentMaterialStream = ms
                    Hv = .PropertyPackage.DW_CalcEnthalpy(ms.GetOverallComposition(), T, P, PropertyPackages.State.Vapor)
                    .Phases(0).Properties.enthalpy = Hv
                    .Phases(0).Properties.massflow = W * wv
                End With

                DRW?.AppendLine()
                DRW?.AppendLine("Outlet Vapor Material Stream: " + ms.ToString())
                DRW?.AppendLine()

            End If

            cp = Me.GraphicObject.OutputConnectors(1)
            If cp.IsAttached Then
                ms = FlowSheet.SimulationObjects(cp.AttachedConnector.AttachedTo.Name)
                With ms
                    .ClearAllProps()
                    .SpecType = StreamSpec.Temperature_and_Pressure
                    .Phases(0).Properties.temperature = T
                    .Phases(0).Properties.pressure = P
                    Dim comp As BaseClasses.Compound
                    For Each comp In .Phases(0).Compounds.Values
                        comp.MoleFraction = Vx(ids.IndexOf(comp.Name))
                        comp.MassFraction = Vwx(ids.IndexOf(comp.Name))
                    Next
                    For Each comp In .Phases(3).Compounds.Values
                        comp.MoleFraction = Vx(ids.IndexOf(comp.Name))
                        comp.MassFraction = Vwx(ids.IndexOf(comp.Name))
                    Next
                    .Phases(0).Properties.enthalpy = If(wv < 1.0#, (H - Hv * wv) / (1 - wv), H)
                    .Phases(0).Properties.massflow = W * (1 - wv)
                End With

                DRW?.AppendLine()
                DRW?.AppendLine("Outlet Liquid Material Stream: " + ms.ToString())
                DRW?.AppendLine()

            End If

            If ReactorOperationMode <> OperationMode.Adiabatic Then
                'energy stream - update energy flow value (kW)
                If GetInletEnergyStream(1) IsNot Nothing Then
                    With GetInletEnergyStream(1)
                        .EnergyFlow = Me.DeltaQ.GetValueOrDefault
                        .GraphicObject.Calculated = True
                        DRW?.AppendLine()
                        DRW?.AppendLine(String.Format("Energy Stream: {0} kW", .EnergyFlow))
                        DRW?.AppendLine()
                    End With
                    WrittenEnergyFlow = Me.DeltaQ.GetValueOrDefault
                End If
            End If

            StoreDebugReport(DRW)

            IObj?.Close()

        End Sub


        ''' <summary>Legacy internal solver method retained for backward compatibility.</summary>
        Public Sub Calculate_Internal_Old(Optional ByVal args As Object = Nothing)

            Dim dynamics As Boolean = False

            If args IsNot Nothing Then dynamics = args

            Dim Qin As Double = 0.0

            'energy stream
            Qin = InletHeatInput()

            Dim DRW = GetDebugWriter()

            Dim IObj As InspectorItem = Host.GetNewInspectorItem()

            Host.CheckAndAdd(IObj, "", "Calculate", If(GraphicObject IsNot Nothing, GraphicObject.Tag, "Temporary Object") & " (" & GetDisplayName() & ")", GetDisplayName() & " Calculation Routine", True)

            IObj?.SetCurrent

            IObj?.Paragraphs.Add("The calculation of chemical equilibrium at specified temperature and pressure is in many ways similar to the calculation of phase equilibrium. In both cases the equilibrium state corresponds to a global minimum of the Gibbs energy subject to a set of material balance constraints.")

            IObj?.Paragraphs.Add("For the phase equilibrium calculation these constraints represent component material balances, and they are usually eliminated explicitly by calculating the molar component amounts in one of the equilibrium phases from that in the other. A similar procedure can be used to convert the chemical equilibrium calculation to an unconstrained optimization problem, through the use of the 'reaction extents' formulation which ensures automatic satisfaction of all material balance constraints.")

            IObj?.Paragraphs.Add("<h3>Chemical reaction equilibrium</h3>")

            IObj?.Paragraphs.Add("In phase equilibrium calculations for a given feed at specified temperature and pressure a material balance must be satisfied for each component in the mixture, the total amount in the combined product phases being identical to that in the feed. When chemical reactions occur, additional degrees of freedom are available, resulting in a set of material balance constraints, which is smaller than the number of components in the mixture.")

            IObj?.Paragraphs.Add("The mixture composition at chemical equilibrium at constant T and p satisfies the condition of minimum Gibbs energy,")

            IObj?.Paragraphs.Add("<m>\min G = \min \sum\limits_{i=1}^{C}{n_i\mu _i} </m>")

            IObj?.Paragraphs.Add("subject to a set of M < C material balance constraints. In addition we must require that")

            IObj?.Paragraphs.Add("<m>n_i \geq 0, i=1,2,...,C</m>")

            IObj?.Paragraphs.Add("The material balance constraints can be formulated in different ways, and the most important formulations are outlined below. To illustrate the concepts, we shall consider a specific example, the combustion of a mixture of 1 mole propane (C3H8) and 5 moles oxygen (02), at 2200 K, 4.0 MPa. Under these conditions the reaction mixture is assumed to contain the following species (components) at equilibrium: C02 (1), CO (2), H20 (3), 02 (4), H2 (5), O (6), H (7) and OH (8).")

            IObj?.Paragraphs.Add("Independent chemical reactions and reaction extents ")

            IObj?.Paragraphs.Add("One approach eliminates the material balance constraints by formulating a complete set of independent chemical reactions between the mixture components. In our example, the following reactions could be chosen:")

            IObj?.Paragraphs.Add("2CO2 <--> 2CO + O2")
            IObj?.Paragraphs.Add("2H2O <--> 2H2 + O2")
            IObj?.Paragraphs.Add("H2 <--> 2H")
            IObj?.Paragraphs.Add("O2 <--> 2O")
            IObj?.Paragraphs.Add("H2 + O2 <--> 2OH")

            IObj?.Paragraphs.Add("Each reaction is characterized by a stoichiometric vector, <mi>\nu</mi>, where the i'th element of the vector represents the stoichiometric coefficient of component i in the reaction, with a negative sign for components on the left hand side and positive on the right hand side. Thus,")

            IObj?.Paragraphs.Add("<m>\nu_1=(-2,2,0,1,0,0,0,0)^T</m>")

            IObj?.Paragraphs.Add("The chosen set of chemical reactions must have linearly independent stoichiometric vectors, i.e., none of the reactions may be linear combinations of other reactions. If e.g. the reaction")

            IObj?.Paragraphs.Add("C02 + H2 <-->	CO + H2O")

            IObj?.Paragraphs.Add("was chosen a candidate for a potential 6th reaction, its stoichiometric vector")

            IObj?.Paragraphs.Add("<m>\nu_6=(-1,1,1,0,-1,0,0,0)^T</m>")

            IObj?.Paragraphs.Add("shows that the choice is illegal, since <mi>\nu_6=1/2(\nu_1-\nu_2)</mi>.")

            IObj?.Paragraphs.Add("The R (here, R = 5) stoichiometric vectors are combined into an C x R matrix E, given by")

            IObj?.Paragraphs.Add("<m>\mathbf{E}=(\nu_1,\nu_2,...,\nu_R)</m>")

            IObj?.Paragraphs.Add("A test for linear independence of the stoichiometric vectors is that the matrix E must be of rank R. Given an initial composition vector <mi>\nu_0</mi> consistent with the overall feed composition, the vector of moles n can be written in the general form")

            IObj?.Paragraphs.Add("<m>\mathbf{n}=\mathbf{n_0}+\sum\limits_{k=1}^{R}{\nu_k\zeta_k} </m>")

            IObj?.Paragraphs.Add("or")

            IObj?.Paragraphs.Add("<m>\mathbf{n}=\mathbf{n_0}+\mathbf{E}\zeta</m>")

            IObj?.Paragraphs.Add("where <mi>\zeta_k</mi> is called the extent of the k'th reaction.")

            IObj?.Paragraphs.Add("The composition vector no can be chosen as the feed composition, if all components present in the feed are also found in the equilibrium mixture. For the present example, the equilibrium concentration of propane is likely to be extremely small (below 10-30) and propane is therefore not included in the vector of possible product components. Some consistent choices of no are")

            IObj?.Paragraphs.Add("<m>\mathbf{n_0}=(3,0,4,0,0,0,0,0)^T</m>")

            IObj?.Paragraphs.Add("(3 moles C02, 4 moles H20) or")

            IObj?.Paragraphs.Add("<m>\mathbf{n_0}=(0,3,0,3.5,4,0,0,0)^T</m>")

            IObj?.Paragraphs.Add("(3 moles CO, 3.5 moles 02, 4 moles H2). An alternative possibility is of course to introduce C3H8 as an additional component in the reaction mixture, together with a reaction involving propane, e.g.")

            IObj?.Paragraphs.Add("C3H8 +502 <--> 3C02 + 4H20")

            IObj?.Paragraphs.Add("in which case the feed composition is chosen as the no-vector.")

            IObj?.Paragraphs.Add("The substitution of the mole vector enables us to formulate the equilibrium calculation in terms of the R independent variable <mi>\zeta _k</mi>, i.e.,")

            IObj?.Paragraphs.Add("<m>\min G=\min G(\mathbf{n}(\zeta _k))</m>")

            IObj?.Paragraphs.Add("At equilibrium the derivatives of G with respect to the reaction extents must equal zero")

            IObj?.Paragraphs.Add("<m>\frac{\partial G}{\partial \zeta_k}=\sum\limits_{i=1}^{C}{\frac{\partial G}{\partial n_i}\frac{\partial n_i}{\partial \zeta_k}}=\sum\limits_{i=1}^{C}{\mu_iE_{i,k}}=0,\space k=1,2,...,R</m>")

            IObj?.Paragraphs.Add("Any suitable procedure can be used for G, and the approach based on reaction extents can be used without essential differences for ideal as well as for non-ideal mixtures.")

            IObj?.Paragraphs.Add("The reaction extent approach is best suited for problems where the number of independent reactions is small, or where the mixture is highly nonideal.")

            IObj?.Paragraphs.Add("<h2>DWSIM Procedure</h2>")

            IObj?.Paragraphs.Add("DWSIM uses an inner loop to converge the reaction extents using information about the equilibrium constant for each reaction,")

            IObj?.Paragraphs.Add("<m>\ln K = \prod{basis^\nu}</m>")

            IObj?.Paragraphs.Add("where K is the equilibrium constant, 'basis' is the reaction basis for each reaction compound (i.e. activity, fugacity, partial pressure, etc.), and <mi>\nu</mi> is the stoichiometric coefficient.")

            IObj?.Paragraphs.Add("<h2>Calculated Parameters</h2>")

            Dim i, j As Integer

            If Me.Conversions Is Nothing Then Me.m_conversions = New Dictionary(Of String, Double)
            If Me.ReactionExtents Is Nothing Then Me.ReactionExtents = New Dictionary(Of String, Double)
            If Me.ComponentConversions Is Nothing Then Me.m_componentconversions = New Dictionary(Of String, Double)

            Me.Validate()

            Me.Reactions.Clear()
            Me.ReactionExtents.Clear()
            Me.Conversions.Clear()
            Me.ComponentConversions.Clear()
            Me.DeltaQ = 0.0#
            Me.DeltaT = 0.0#

            Dim rx As Reaction
            Dim ims As MaterialStream

            If dynamics Then
                ims = AccumulationStream
            Else
                ims = GetInletMaterialStream(0).Clone()
            End If

            Dim pp As PropertyPackages.PropertyPackage = Me.PropertyPackage
            Dim ppr As New PropertyPackages.RaoultPropertyPackage()

            DRW?.AppendLine(String.Format("Calculation Mode: {0}", ReactorOperationMode))
            DRW?.AppendLine(String.Format("Defined Outlet Temperature: {0} K", OutletTemperature))
            DRW?.AppendLine(String.Format("Defined Pressure Drop: {0} Pa", DeltaP.GetValueOrDefault()))
            DRW?.AppendLine()

            DRW?.AppendLine("Inlet Material Stream: " + GetInletMaterialStream(0).ToString())
            DRW?.AppendLine()

            ims.SetFlowsheet(Me.FlowSheet)
            ims.SetPropertyPackage(PropertyPackage)

            For Each comp In ims.Phases(0).Compounds.Values
                If comp.ConstantProperties.IG_Enthalpy_of_Formation_25C = 0.0 And comp.ConstantProperties.OriginalDB <> "ChemSep" Then
                    If FlowSheet IsNot Nothing Then
                        FlowSheet.ShowMessage(L10n.T("Enthalpy of Formation data for compound '{0}' is missing or equal to 0, may impact equilibrium/composition calculations.", comp.Name), IFlowsheet.MessageType.Warning)
                    End If
                End If
                If comp.ConstantProperties.IG_Gibbs_Energy_of_Formation_25C = 0.0 And comp.ConstantProperties.OriginalDB <> "ChemSep" Then
                    If FlowSheet IsNot Nothing Then
                        FlowSheet.ShowMessage(L10n.T("Gibbs Energy of Formation data for compound '{0}' is missing or equal to 0, may impact equilibrium/composition calculations.", comp.Name), IFlowsheet.MessageType.Warning)
                    End If
                End If
            Next

            'Reactants Enthalpy (kJ/kg * kg/s = kW) (ISOTHERMIC)

            Dim Hr0 As Double
            Hr0 = ims.Phases(0).Properties.enthalpy.GetValueOrDefault * ims.Phases(0).Properties.massflow.GetValueOrDefault

            Dim tmp As IFlashCalculationResult

            'Copy results to upstream MS

            Dim xl, xv, H, S, wtotalx, wtotaly As Double
            pp.CurrentMaterialStream = ims

            T0 = ims.Phases(0).Properties.temperature.GetValueOrDefault
            ims.Phases(0).Properties.pressure -= DeltaP.GetValueOrDefault
            P = ims.Phases(0).Properties.pressure.GetValueOrDefault
            P0 = 101325

            If dynamics Then
                T = ims.GetTemperature()
            Else
                Select Case Me.ReactorOperationMode
                    Case OperationMode.Adiabatic
                        T = OutletTemperature
                        If T <= 0.0 OrElse Math.Abs(T - T0) > 100.0 Then T = T0
                    Case OperationMode.Isothermic
                        T = T0
                    Case OperationMode.OutletTemperature
                        T = OutletTemperature
                End Select
            End If

            'check active reactions (equilibrium only) in the reaction set

            For Each rxnsb As ReactionSetBase In FlowSheet.ReactionSets(Me.ReactionSetID).Reactions.Values
                If FlowSheet.Reactions(rxnsb.ReactionID).ReactionType = ReactionType.Equilibrium And rxnsb.IsActive Then
                    Me.Reactions.Add(rxnsb.ReactionID)
                    Me.ReactionExtents.Add(rxnsb.ReactionID, 0)
                End If
            Next

            pp.CurrentMaterialStream = ims
            ppr.CurrentMaterialStream = ims

            'initial estimates for reaction extents

            tms = ims.Clone()
            tms.SetFlowsheet(ims.FlowSheet)

            Me.ComponentConversions.Clear()
            Me.ComponentIDs = New List(Of String)

            'r: number of reactions
            'c: number of components
            'i,j: iterators

            i = 0
            For Each rxid As String In Me.Reactions
                rx = FlowSheet.Reactions(rxid)
                If Not rx.Components.ContainsKey(rx.BaseReactant) Then
                    Throw New Exception(L10n.T("A base reactant isn't defined for reaction '{0}'.", rx.Name))
                End If
                j = 0
                For Each comp As ReactionStoichBase In rx.Components.Values
                    If Not Me.ComponentIDs.Contains(comp.CompName) Then
                        Me.ComponentIDs.Add(comp.CompName)
                        Me.ComponentConversions.Add(comp.CompName, 0)
                    End If
                    j += 1
                Next
                i += 1
            Next

            r = Me.Reactions.Count - 1
            c = Me.ComponentIDs.Count - 1

            ReDim E(c, r)

            'E: matrix of stoichometric coefficients

            i = 0
            For Each rxid As String In Me.Reactions
                rx = FlowSheet.Reactions(rxid)
                j = 0
                For Each cname As String In Me.ComponentIDs
                    If rx.Components.ContainsKey(cname) Then
                        E(j, i) = rx.Components(cname).StoichCoeff
                    Else
                        E(j, i) = 0.0
                    End If
                    j += 1
                Next
                i += 1
            Next

            Dim fm0(c), N0tot, W0tot, wm0 As Double

            N0.Clear()
            DN.Clear()
            N.Clear()

            For Each cname As String In Me.ComponentIDs
                N0.Add(cname, ims.Phases(0).Compounds(cname).MolarFlow.GetValueOrDefault)
                DN.Add(cname, 0)
                N.Add(cname, ims.Phases(0).Compounds(cname).MolarFlow.GetValueOrDefault)
                wm0 += ims.Phases(0).Compounds(cname).MassFlow.GetValueOrDefault
            Next

            N0.Values.CopyTo(fm0, 0)

            N0tot = ims.Phases(0).Properties.molarflow.GetValueOrDefault
            W0tot = ims.Phases(0).Properties.massflow.GetValueOrDefault

            Ninerts = N0tot - Sum(fm0)
            Winerts = W0tot - wm0

            Dim lbound(Me.ReactionExtents.Count - 1) As Double
            Dim ubound(Me.ReactionExtents.Count - 1) As Double

            Dim bounds As New List(Of Double)

            i = 0
            For Each rxid As String In Me.Reactions
                rx = FlowSheet.Reactions(rxid)
                For Each comp As ReactionStoichBase In rx.Components.Values
                    bounds.Add(Math.Abs(N0(comp.CompName) / comp.StoichCoeff))
                Next
                i += 1
            Next

            i = 0
            For Each rxid As String In Me.Reactions
                lbound(i) = -bounds.Max
                ubound(i) = bounds.Max
                i += 1
            Next

            Dim m As Integer = 0

            Dim REx(r), REx0(r) As Double

            If (UsePreviousSolution Or dynamics) And PreviousReactionExtents.Count > 0 Then
                REx = PreviousReactionExtents.Values.ToArray()
                REx0 = PreviousReactionExtents.Values.ToArray()
            End If

            IObj?.Paragraphs.Add(String.Format("Initial Estimates for Reaction Extents: {0}", REx.ToMathArrayString))

            Dim g0, g1 As Double

            Dim RExNR(REx.Length - 1) As Double

            IObj?.SetCurrent

            g0 = FunctionValue2G(RExNR)

            IObj?.SetCurrent

            IObj?.Paragraphs.Add(String.Format("Initial Gibbs Energy: {0}", g0))

            DRW?.AppendLine()
            DRW?.AppendLine(String.Format("Initial Gibbs Energy: {0}", g0))
            DRW?.AppendLine(String.Format("Initial Estimate for Reaction Extents: {0}", REx.ToArrayString()))
            DRW?.AppendLine()

            Me.InitialGibbsEnergy = g0

            MinVal = Math.Min(lbound.Min, REx.Min)
            MaxVal = Math.Max(ubound.Max, REx.Max)

            Dim CalcFinished As Boolean = False

            Dim TLast As Double = T0 'remember T for iteration loops
            Dim cnt As Integer = 0

            Dim errval, sumerr, penval As Double

            rv = Reactions.Where(Function(rx0) FlowSheet.Reactions(rx0).ReactionPhase = PhaseName.Vapor).Count
            rl = Reactions.Where(Function(rx0) FlowSheet.Reactions(rx0).ReactionPhase = PhaseName.Liquid).Count

            Dim efunc As Func(Of Double, Double) =
                Function(Tx)

                    T = Tx

                    DRW?.AppendLine(String.Format("[External Iteration {0}] Temperature Estimate: {1} K", cnt, T))

                    Dim IObj2 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                    Inspector.Host.CheckAndAdd(IObj2, "", "Calculate", "Equilibrium Reactor Convergence Temperature Loop Iteration #" & cnt, "", True)

                    'solve using newton's method

                    Dim x(r), newx(r) As Double

                    Dim niter As Integer

                    x = REx
                    niter = 0
                    NoPenVal = False

                    Do

                        IObj2?.SetCurrent

                        Dim IObj3 As InspectorItem = Host.GetNewInspectorItem()

                        Inspector.Host.CheckAndAdd(IObj3, "", "Calculate", "Equilibrium Reactor Reaction Extents Convergence Loop Iteration #" & niter, "", True)

                        IObj3?.SetCurrent

                        IObj3?.Paragraphs.Add(String.Format("Tentative Reaction Extents: {0}", x.ToMathArrayString()))

                        DRW?.AppendLine(String.Format("[Internal Iteration {0}] Tentative Reaction Extents: {1}", niter, x.ToArrayString()))

                        Dim xs As Double

                        Dim variables As New List(Of Double)
                        For i = 0 To r
                            xs = Scaler.Scale(x(i), MinVal, MaxVal, 0.0, 1.0)
                            variables.Add(Math.Log(xs))
                        Next

                        Dim solver3 As New Optimization.NewtonSolver
                        solver3.MaxIterations = InternalLoopMaximumIterations
                        solver3.Tolerance = InternalLoopTolerance
                        solver3.EnableDamping = True

                        Dim esolv As IExternalNonLinearSystemSolver = Nothing
                        If FlowSheet.ExternalSolvers.ContainsKey(ExternalSolverID) Then
                            esolv = FlowSheet.ExternalSolvers(ExternalSolverID)
                        End If

                        errval = 0.0
                        sumerr = 0.0

                        Dim fval As Double()

                        If esolv IsNot Nothing Then
                            Dim iit As Integer = 0
                            newx = esolv.Solve(Function(x1)
                                                   FlowSheet.CheckStatus()
                                                   fval = FunctionValue2N(x1, False, IObj3)
                                                   IObj3?.Paragraphs.Add(String.Format("[Iteration {0}] Absolute Sum of Squared Error Functions: {1}", iit, fval.AbsSqrSumY()))
                                                   iit += 1
                                                   Return fval
                                               End Function, Nothing, Nothing, variables.ToArray(),
                                                        InternalLoopMaximumIterations, InternalLoopTolerance)

                        Else
                            newx = solver3.Solve(Function(x1)
                                                     FlowSheet.CheckStatus()
                                                     fval = FunctionValue2N(x1, True, IObj3)
                                                     IObj3?.Paragraphs.Add(String.Format("[Iteration {0} - Ideal] Absolute Sum of Squared Error Functions: {1}", solver3.Iterations, fval.AbsSqrSumY()))
                                                     Return fval
                                                 End Function, variables.ToArray())
                            newx = solver3.Solve(Function(x1)
                                                     FlowSheet.CheckStatus()
                                                     fval = FunctionValue2N(x1, False, IObj3)
                                                     IObj3?.Paragraphs.Add(String.Format("[Iteration {0}] Absolute Sum of Squared Error Functions: {1}", solver3.Iterations, fval.AbsSqrSumY()))
                                                     Return fval
                                                 End Function, newx)
                        End If

                        FlowSheet.CheckStatus()

                        errval = FunctionValue2N(newx, False, IObj3).AbsSqrSumY()

                        newx = newx.Select(Function(xi) Scaler.UnScale(Math.Exp(xi), MinVal, MaxVal, 0.0, 1.0)).ToArray

                        sumerr = x.SubtractY(newx).AbsSqrSumY

                        x = newx

                        IObj3?.Paragraphs.Add(String.Format("Updated Reaction Extents: {0}", newx.ToMathArrayString))

                        DRW?.AppendLine(String.Format("[Internal Iteration {0}] Error: {1}, Updated Reaction Extents: {2}", niter, errval, newx.ToArrayString()))

                        niter += 1

                        IObj3?.Close()

                    Loop Until errval < InternalLoopTolerance Or niter >= InternalLoopMaximumIterations

                    If niter >= InternalLoopMaximumIterations Then Throw New Exception(FlowSheet.GetTranslatedString("Nmeromximodeiteraesa3"))

                    penval = Math.Abs(ReturnPenaltyValue())

                    DRW?.AppendLine(String.Format("[External Iteration {0}] Penalty Value: {1}", cnt, penval))

                    If penval > 0.01 And ReactorOperationMode <> OperationMode.Adiabatic Then
                        Throw New Exception(L10n.T("Solution led to negative mole fractions."))
                    End If

                    REx = x

                    IObj2?.SetCurrent

                    i = 0
                    For Each r As String In Me.Reactions

                        'process reaction i

                        rx = FlowSheet.Reactions(r)

                        If rx.Tmax = 0 Then rx.Tmax = 2000

                        If T >= rx.Tmin And T <= rx.Tmax Then
                            ReactionExtents(r) = REx(i)
                        Else
                            ReactionExtents(r) = 0.0
                        End If

                        i += 1

                    Next

                    PreviousReactionExtents = New Dictionary(Of String, Double)(ReactionExtents)

                    Dim DHr, Hp As Double

                    DHr = 0

                    i = 0
                    Do
                        'process reaction i
                        rx = FlowSheet.Reactions(Me.Reactions(i))

                        Dim id(rx.Components.Count - 1) As String
                        Dim stcoef(rx.Components.Count - 1) As Double
                        Dim bcidx As Integer = 0
                        j = 0
                        For Each sb As ReactionStoichBase In rx.Components.Values
                            id(j) = sb.CompName
                            stcoef(j) = sb.StoichCoeff
                            If sb.IsBaseReactant Then bcidx = j
                            j += 1
                        Next

                        'Heat released (or absorbed) (kJ/s = kW) (Ideal Gas)
                        If rx.Components(rx.BaseReactant).StoichCoeff > 0 Then
                            DHr += -rx.ReactionHeat * Me.ReactionExtents(Me.Reactions(i)) * rx.Components(rx.BaseReactant).StoichCoeff / 1000.0
                        Else
                            DHr += rx.ReactionHeat * Me.ReactionExtents(Me.Reactions(i)) * rx.Components(rx.BaseReactant).StoichCoeff / 1000.0
                        End If

                        i += 1
                    Loop Until i = Me.Reactions.Count

                    'Ideal Gas Reactants Enthalpy (kJ/kg * kg/s = kW)
                    'Hid_r += 0 'ppr.RET_Hid(298.15, ims.Phases(0).Properties.temperature.GetValueOrDefault, PropertyPackages.Phase.Mixture) * ims.Phases(0).Properties.massflow.GetValueOrDefault

                    ' comp. conversions
                    For Each sb As Compound In ims.Phases(0).Compounds.Values
                        If Me.ComponentConversions.ContainsKey(sb.Name) Then
                            Me.ComponentConversions(sb.Name) = -DN(sb.Name) / N0(sb.Name)
                        End If
                    Next

                    'Check to see if are negative molar fractions.
                    Dim sum1 As Double = 0
                    For Each subst As Compound In tms.Phases(0).Compounds.Values
                        If subst.MoleFraction.GetValueOrDefault < 0 Then
                            subst.MolarFlow = 0.0
                        Else
                            sum1 += subst.MolarFlow.GetValueOrDefault
                        End If
                    Next
                    For Each subst As Compound In tms.Phases(0).Compounds.Values
                        subst.MoleFraction = subst.MolarFlow.GetValueOrDefault / sum1
                    Next

                    ims = tms.Clone
                    ims.SetFlowsheet(tms.FlowSheet)

                    IObj2?.SetCurrent

                    Dim erfunc As Double = 0.0

                    Select Case Me.ReactorOperationMode

                        Case OperationMode.Adiabatic

                            ims.SpecType = StreamSpec.Pressure_and_Enthalpy

                            'Products Enthalpy (kJ/kg * kg/s = kW)

                            Hp = (Hr0 + DHr) / ims.GetMassFlow()

                            ims.SetMassEnthalpy(Hp + Qin / W0tot)

                            ims.Calculate(True, True)

                            'Heat (kW)

                            Me.DeltaQ = 0

                            T = (T * 0.5 + ims.GetTemperature() * 0.5)

                            erfunc = Math.Abs(OutletTemperature - T)

                            OutletTemperature = T

                            Me.DeltaT = T - T0

                        Case OperationMode.Isothermic

                            ims.SpecType = StreamSpec.Temperature_and_Pressure
                            ims.Calculate(True, True)

                            'Products Enthalpy (kJ/kg * kg/s = kW)
                            Hp = ims.Phases(0).Properties.enthalpy.GetValueOrDefault * ims.Phases(0).Properties.massflow.GetValueOrDefault

                            'Heat (kW)
                            Me.DeltaQ = Hp - Hr0 - DHr

                            Me.DeltaT = 0
                            CalcFinished = True

                        Case OperationMode.OutletTemperature

                            Dim Tout As Double = Me.OutletTemperature

                            Me.DeltaT = Tout - T

                            ims.Phases(0).Properties.temperature = Tout

                            ims.SpecType = StreamSpec.Temperature_and_Pressure

                            ims.Calculate(True, True)

                            'Products Enthalpy (kJ/kg * kg/s = kW)
                            Hp = ims.Phases(0).Properties.enthalpy.GetValueOrDefault * ims.Phases(0).Properties.massflow.GetValueOrDefault

                            'Heat (kW)
                            Me.DeltaQ = Hp - Hr0 - DHr
                            CalcFinished = True

                    End Select

                    cnt += 1

                    If cnt >= ExternalLoopMaximumIterations Then Throw New Exception(FlowSheet.GetTranslatedString("Nmeromximodeiteraesa3"))

                    IObj2?.Paragraphs.Add(String.Format("Temperature Loop Enthalpy Error: {0}", erfunc))

                    IObj2?.Close()

                    DRW?.AppendLine(String.Format("[External Iteration {0}] Updated Temperature: {1}", cnt, T))

                    DRW?.AppendLine(String.Format("[External Iteration {0}] Enthalpy Error: {1}", cnt, erfunc))

                    Return erfunc

                End Function

            If ReactorOperationMode = OperationMode.Adiabatic Then
                Dim adberror As Double
                Do
                    adberror = efunc.Invoke(T)
                Loop Until adberror <= 0.1
                If penval > 0.01 Then
                    Dim keys = PreviousReactionExtents.Keys.ToArray()
                    i = 0
                    For Each key In keys
                        PreviousReactionExtents(key) = REx0(i)
                        ReactionExtents(key) = REx0(i)
                        i += 1
                    Next
                    Throw New Exception(L10n.T("Solution led to negative mole fractions."))
                End If
            Else
                efunc.Invoke(T)
            End If

            If errval > InternalLoopTolerance Then
                Throw New Exception(L10n.T("Invalid solution"))
            End If

            'reevaluate function

            tms.Phases(0).Properties.temperature = T

            g1 = FunctionValue2G(REx)

            Me.FinalGibbsEnergy = g1

            IObj?.Paragraphs.Add(String.Format("Final Gibbs Energy: {0}", g1))

            DRW?.AppendLine()
            DRW?.AppendLine(String.Format("Final Gibbs Energy: {0}", g1))

            IObj?.Paragraphs.Add(String.Format("Final Reaction Extents: {0}", REx.ToMathArrayString()))

            DRW?.AppendLine(String.Format("Final Reaction Extents: {0}", REx.ToArrayString()))

            Dim W As Double = ims.Phases(0).Properties.massflow.GetValueOrDefault

            pp.CurrentMaterialStream = ims

            IObj?.SetCurrent

            'do a flash calc (calculate final temperature/enthalpy)
            tmp = pp.CalculateEquilibrium2(FlashCalculationType.PressureTemperature, ims.Phases(0).Properties.pressure.GetValueOrDefault, ims.Phases(0).Properties.temperature.GetValueOrDefault, 0)

            'Return New Object() {xl, xv, T, P, H, S, 1, 1, Vx, Vy}
            Dim wv, Vx(ims.Phases(0).Compounds.Count - 1), Vy(ims.Phases(0).Compounds.Count - 1), Vwx(ims.Phases(0).Compounds.Count - 1), Vwy(ims.Phases(0).Compounds.Count - 1) As Double
            xl = tmp.GetLiquidPhase1MoleFraction
            xv = tmp.GetVaporPhaseMoleFraction
            wv = tmp.GetVaporPhaseMassFraction
            T = ims.Phases(0).Properties.temperature.GetValueOrDefault
            P = ims.Phases(0).Properties.pressure.GetValueOrDefault
            H = tmp.CalculatedEnthalpy
            S = tmp.CalculatedEntropy
            Vx = tmp.GetLiquidPhase1MoleFractions
            GetTotalLiquid(tmp, xl, Vx)
            Vy = tmp.GetVaporPhaseMoleFractions
            'an absent phase leaves its outlet empty, with the overall composition of the product
            If xl = 0.0# OrElse Vx.Sum() <= 0.0# Then Vx = ims.GetOverallComposition()
            If xv = 0.0# OrElse Vy.Sum() <= 0.0# Then Vy = ims.GetOverallComposition()

            Dim ids = ims.PropertyPackage.RET_VNAMES().ToList

            Dim ms As MaterialStream
            Dim cp As IConnectionPoint
            cp = Me.GraphicObject.InputConnectors(0)
            If cp.IsAttached Then
                ms = FlowSheet.SimulationObjects(cp.AttachedConnector.AttachedFrom.Name)
                Dim comp As BaseClasses.Compound
                For Each comp In ms.Phases(0).Compounds.Values
                    wtotalx += Vx(ids.IndexOf(comp.Name)) * comp.ConstantProperties.Molar_Weight
                    wtotaly += Vy(ids.IndexOf(comp.Name)) * comp.ConstantProperties.Molar_Weight
                Next
                For Each comp In ms.Phases(0).Compounds.Values
                    Vwx(ids.IndexOf(comp.Name)) = Vx(ids.IndexOf(comp.Name)) * comp.ConstantProperties.Molar_Weight / wtotalx
                    Vwy(ids.IndexOf(comp.Name)) = Vy(ids.IndexOf(comp.Name)) * comp.ConstantProperties.Molar_Weight / wtotaly
                Next
            End If

            OutletTemperature = T

            Dim Hv As Double

            cp = Me.GraphicObject.OutputConnectors(0)
            If cp.IsAttached Then
                ms = FlowSheet.SimulationObjects(cp.AttachedConnector.AttachedTo.Name)
                With ms
                    .ClearAllProps()
                    .SpecType = StreamSpec.Temperature_and_Pressure
                    .Phases(0).Properties.temperature = T
                    .Phases(0).Properties.pressure = P
                    Dim comp As BaseClasses.Compound
                    For Each comp In .Phases(0).Compounds.Values
                        comp.MoleFraction = Vy(ids.IndexOf(comp.Name))
                        comp.MassFraction = Vwy(ids.IndexOf(comp.Name))
                    Next
                    For Each comp In .Phases(2).Compounds.Values
                        comp.MoleFraction = Vy(ids.IndexOf(comp.Name))
                        comp.MassFraction = Vwy(ids.IndexOf(comp.Name))
                    Next
                    .PropertyPackage.CurrentMaterialStream = ms
                    Hv = .PropertyPackage.DW_CalcEnthalpy(ms.GetOverallComposition(), T, P, PropertyPackages.State.Vapor)
                    .Phases(0).Properties.enthalpy = Hv
                    .Phases(0).Properties.massflow = W * wv
                End With

                DRW?.AppendLine()
                DRW?.AppendLine("Outlet Vapor Material Stream: " + ms.ToString())
                DRW?.AppendLine()

            End If

            cp = Me.GraphicObject.OutputConnectors(1)
            If cp.IsAttached Then
                ms = FlowSheet.SimulationObjects(cp.AttachedConnector.AttachedTo.Name)
                With ms
                    .ClearAllProps()
                    .SpecType = StreamSpec.Temperature_and_Pressure
                    .Phases(0).Properties.temperature = T
                    .Phases(0).Properties.pressure = P
                    Dim comp As BaseClasses.Compound
                    For Each comp In .Phases(0).Compounds.Values
                        comp.MoleFraction = Vx(ids.IndexOf(comp.Name))
                        comp.MassFraction = Vwx(ids.IndexOf(comp.Name))
                    Next
                    For Each comp In .Phases(3).Compounds.Values
                        comp.MoleFraction = Vx(ids.IndexOf(comp.Name))
                        comp.MassFraction = Vwx(ids.IndexOf(comp.Name))
                    Next
                    .Phases(0).Properties.enthalpy = If(wv < 1.0#, (H - Hv * wv) / (1 - wv), H)
                    .Phases(0).Properties.massflow = W * (1 - wv)
                End With

                DRW?.AppendLine()
                DRW?.AppendLine("Outlet Liquid Material Stream: " + ms.ToString())
                DRW?.AppendLine()

            End If

            If ReactorOperationMode <> OperationMode.Adiabatic Then
                'energy stream - update energy flow value (kW)
                If GetInletEnergyStream(1) IsNot Nothing Then
                    With GetInletEnergyStream(1)
                        .EnergyFlow = Me.DeltaQ.GetValueOrDefault
                        .GraphicObject.Calculated = True
                        DRW?.AppendLine()
                        DRW?.AppendLine(String.Format("Energy Stream: {0} kW", .EnergyFlow))
                        DRW?.AppendLine()
                    End With
                    WrittenEnergyFlow = Me.DeltaQ.GetValueOrDefault
                End If
            End If

            StoreDebugReport(DRW)

            IObj?.Close()

        End Sub

        ''' <summary>Clears the calculated results from the outlet material streams.</summary>
        Public Overrides Sub DeCalculate()

            Dim j As Integer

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

            cp = Me.GraphicObject.OutputConnectors(1)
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

                If prop.StartsWith("PROP_") Then

                    Dim propidx As Integer = Convert.ToInt32(prop.Split("_")(2))

                    Select Case propidx

                        Case 0
                            'PROP_EQ_0	Pressure Drop
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.deltaP, Me.DeltaP.GetValueOrDefault)
                        Case 1
                            'PROP_EQ_1	Outlet Temperature
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.temperature, Me.OutletTemperature)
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
                            End Select
                        Case "Initial Gibbs Energy"
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.InitialGibbsEnergy)
                        Case "Final Gibbs Energy"
                            value = SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.FinalGibbsEnergy)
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
                                If rx2 IsNot Nothing AndAlso ReactionExtents.ContainsKey(rx2.ID) Then
                                    value = SystemsOfUnits.Converter.ConvertFromSI(su.molarflow, ReactionExtents(rx2.ID))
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
                    For i = 0 To 1
                        proplist.Add("PROP_EQ_" + CStr(i))
                    Next
                Case PropertyType.WR
                    For i = 0 To 1
                        proplist.Add("PROP_EQ_" + CStr(i))
                    Next
                Case PropertyType.ALL, PropertyType.RO
                    For i = 0 To 1
                        proplist.Add("PROP_EQ_" + CStr(i))
                    Next
                    proplist.Add("Calculation Mode")
                    proplist.Add("Initial Gibbs Energy")
                    proplist.Add("Final Gibbs Energy")
                    For Each item In ComponentConversions
                        proplist.Add(item.Key + ": Conversion")
                    Next
                    For Each item In ReactionExtents
                        Dim rx = FlowSheet.Reactions(item.Key)
                        proplist.Add(rx.Name + ": Extent")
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
                    'PROP_HT_0	Pressure Drop
                    Me.DeltaP = SystemsOfUnits.Converter.ConvertToSI(su.deltaP, propval)
                Case 1
                    'PROP_EQ_1	Outlet Temperature
                    Me.OutletTemperature = SystemsOfUnits.Converter.ConvertToSI(su.temperature, propval)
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

                If prop.StartsWith("PROP_") Then

                    Try

                        Dim propidx As Integer = Convert.ToInt32(prop.Split("_")(2))

                        Select Case propidx

                            Case 0
                                'PROP_HT_0	Pressure Drop
                                value = su.deltaP
                            Case 1
                                'PROP_EQ_1	Outlet Temperature
                                value = su.temperature
                        End Select

                        Return value

                    Catch ex As Exception

                        Return ""

                    End Try

                Else

                    Select Case prop
                        Case "Calculation Mode"
                            Return ""
                        Case "Initial Gibbs Energy", "Final Gibbs Energy"
                            value = su.heatflow
                        Case Else
                            If prop.Contains("Conversion") Then value = "%"
                            If prop.Contains("Extent") Then value = su.molarflow
                    End Select

                    Return value

                End If

            End If

        End Function

        ''' <summary>Returns the icon bitmap as a byte array.</summary>
        Public Overrides Function GetIconBitmapBytes() As Byte()

            Return GetBytesFromResource("DWSIM.UnitOperations.reactor_equilibrium.png")

        End Function

        ''' <summary>Returns the localised display description for this reactor.</summary>
        Public Overrides Function GetDisplayDescription() As String
            Return ResMan.GetLocalString("EQUIL_Desc")
        End Function

        ''' <summary>Returns the localised display name for this reactor.</summary>
        Public Overrides Function GetDisplayName() As String
            Return ResMan.GetLocalString("EQUIL_Name")
        End Function

        ''' <summary>Gets a value indicating whether this reactor is compatible with mobile/cross-platform interfaces.</summary>
        Public Overrides ReadOnly Property MobileCompatible As Boolean
            Get
                Return True
            End Get
        End Property

        ''' <summary>Restores the reactor state, including reaction extents and component IDs, from XML.</summary>
        Public Overrides Function LoadData(data As System.Collections.Generic.List(Of System.Xml.Linq.XElement)) As Boolean

            MyBase.LoadData(data)

            SanitizeTolerances(Nothing)

            Dim ci As Globalization.CultureInfo = Globalization.CultureInfo.InvariantCulture

            Dim elm As XElement = (From xel2 As XElement In data Select xel2 Where xel2.Name = "ReactionExtents").LastOrDefault

            If Not elm Is Nothing Then
                ReactionExtents = New Dictionary(Of String, Double)
                For Each xel2 As XElement In (From xel As XElement In data Select xel Where xel.Name = "ReactionExtents").LastOrDefault.Elements
                    ReactionExtents.Add(xel2.@ID, Double.Parse(xel2.@Value, ci))
                Next
            End If

            elm = (From xel2 As XElement In data Select xel2 Where xel2.Name = "PreviousReactionExtents").LastOrDefault

            If Not elm Is Nothing Then
                PreviousReactionExtents = New Dictionary(Of String, Double)
                For Each xel2 As XElement In (From xel As XElement In data Select xel Where xel.Name = "PreviousReactionExtents").LastOrDefault.Elements
                    PreviousReactionExtents.Add(xel2.@ID, Double.Parse(xel2.@Value, ci))
                Next
            End If

            Return True

        End Function

        ''' <summary>Serializes the reactor state, including reaction extents and component IDs, to XML.</summary>
        Public Overrides Function SaveData() As System.Collections.Generic.List(Of System.Xml.Linq.XElement)

            Dim elements As System.Collections.Generic.List(Of System.Xml.Linq.XElement) = MyBase.SaveData()
            Dim ci As Globalization.CultureInfo = Globalization.CultureInfo.InvariantCulture

            With elements
                .Remove(.Where(Function(e) e.Name = "ReactionExtents").FirstOrDefault)
                .Add(New XElement("ReactionExtents"))
                For Each kvp In ReactionExtents
                    .Item(.Count - 1).Add(New XElement("ReactionExtent", New XAttribute("ID", kvp.Key), New XAttribute("Value", kvp.Value.ToString(ci))))
                Next
                .Remove(.Where(Function(e) e.Name = "PreviousReactionExtents").FirstOrDefault)
                .Add(New XElement("PreviousReactionExtents"))
                For Each kvp In ReactionExtents
                    .Item(.Count - 1).Add(New XElement("ReactionExtent", New XAttribute("ID", kvp.Key), New XAttribute("Value", kvp.Value.ToString(ci))))
                Next
            End With

            Return elements

        End Function


        ''' <summary>Generates a plain-text report of the reactor results using the specified units and format.</summary>
        Public Overrides Function GetReport(su As IUnitsOfMeasure, ci As Globalization.CultureInfo, numberformat As String) As String

            Dim str As New Text.StringBuilder

            str.AppendLine("Reactor: " & Me.GraphicObject.Tag)
            str.AppendLine(L10n.T("Property Package: {0}", Me.PropertyPackage.ComponentName))
            str.AppendLine()
            str.AppendLine(L10n.T("Calculation Parameters"))
            str.AppendLine()
            str.AppendLine(("    " & L10n.T("Calculation mode: {0}", ReactorOperationMode.ToString)))
            str.AppendLine(("    " & L10n.T("Pressure drop: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.DeltaP.GetValueOrDefault).ToString(numberformat, ci), su.deltaP)))
            str.AppendLine()
            str.AppendLine("Results")
            str.AppendLine()
            Select Case Me.ReactorOperationMode
                Case OperationMode.Adiabatic
                    str.AppendLine(("    " & L10n.T("Outlet Temperature: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.temperature, Me.OutletTemperature).ToString(numberformat, ci), su.temperature)))
                Case OperationMode.Isothermic
                    str.AppendLine(("    " & L10n.T("Heat added/removed: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ.GetValueOrDefault).ToString(numberformat, ci), su.heatflow)))
                Case OperationMode.OutletTemperature
                    str.AppendLine(("    " & L10n.T("Outlet Temperature: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.temperature, Me.OutletTemperature).ToString(numberformat, ci), su.temperature)))
                    str.AppendLine(("    " & L10n.T("Heat added/removed: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ.GetValueOrDefault).ToString(numberformat, ci), su.heatflow)))
            End Select
            str.AppendLine(("    " & L10n.T("Initial Gibbs Free Energy Value: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.InitialGibbsEnergy).ToString(numberformat, ci), su.heatflow)))
            str.AppendLine(("    " & L10n.T("Final Gibbs Free Energy Value: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.FinalGibbsEnergy).ToString(numberformat, ci), su.heatflow)))
            str.AppendLine()
            str.AppendLine(L10n.T("Reaction Extents"))
            str.AppendLine()
            If Not Me.ReactionExtents Is Nothing Then
                For Each dbl As KeyValuePair(Of String, Double) In Me.ReactionExtents
                    If dbl.Value > 0.0# Then str.AppendLine("    " & Me.GetFlowsheet.Reactions(dbl.Key).Name & ": " & dbl.Value.ToString(numberformat, ci))
                Next
            End If
            str.AppendLine()
            str.AppendLine(L10n.T("Compound Conversions"))
            str.AppendLine()
            For Each dbl As KeyValuePair(Of String, Double) In Me.ComponentConversions
                If dbl.Value > 0 Then str.AppendLine("    " & dbl.Key & ": " & (dbl.Value * 100).ToString(numberformat, ci) & "%")
            Next
            Return str.ToString

        End Function

        ''' <summary>Generates a structured report of the reactor results as a list of typed tuples.</summary>
        Public Overrides Function GetStructuredReport() As List(Of Tuple(Of ReportItemType, String()))

            Dim su As IUnitsOfMeasure = GetFlowsheet().FlowsheetOptions.SelectedUnitSystem
            Dim nf = GetFlowsheet().FlowsheetOptions.NumberFormat

            Dim list As New List(Of Tuple(Of ReportItemType, String()))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {L10n.T("Results Report for Equilibrium Reactor '{0}'", Me.GraphicObject.Tag)}))
            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.SingleColumn, New String() {L10n.T("Calculated successfully on {0}", LastUpdated.ToString)}))


            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {L10n.T("Calculation Parameters")}))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.DoubleColumn, New String() {L10n.T("Calculation Mode"), ReactorOperationMode.ToString}))
            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn, New String() {L10n.T("Pressure Drop"), SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.DeltaP.GetValueOrDefault).ToString(nf), su.deltaP}))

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
            End Select

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                    New String() {L10n.T("Initial Gibbs Free Energy"),
                    InitialGibbsEnergy.ConvertFromSI(su.heatflow).ToString(nf),
                    su.enthalpy}))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                    New String() {L10n.T("Final Gibbs Free Energy"),
                    FinalGibbsEnergy.ConvertFromSI(su.heatflow).ToString(nf),
                    su.enthalpy}))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {L10n.T("Reaction Extents")}))
            If Not Me.Conversions Is Nothing Then
                For Each dbl As KeyValuePair(Of String, Double) In Me.ReactionExtents
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {Me.GetFlowsheet.Reactions(dbl.Key).Name,
                            (dbl.Value * 100).ConvertFromSI(su.molarflow).ToString(nf), su.molarflow}))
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
            Else
                Return p
            End If
        End Function

    End Class

End Namespace

