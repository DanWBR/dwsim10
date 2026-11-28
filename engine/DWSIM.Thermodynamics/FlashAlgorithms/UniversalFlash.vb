'    DWSIM Universal Flash Algorithm
'    Copyright 2020 Daniel Wagner O. de Medeiros
'              2021 Gregor Reichert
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

Imports System.Math
Imports System.Xml.Serialization
Imports DWSIM.Interfaces.Enums

Namespace PropertyPackages.Auxiliary.FlashAlgorithms

    Public Class UniversalFlash

        Inherits FlashAlgorithm

        <XmlIgnore> Public Shared UserDefinedFlash As UserDefinedFlash

        Public Sub New()
            MyBase.New
            Order = 0
        End Sub

        Public Overrides ReadOnly Property AlgoType As Interfaces.Enums.FlashMethod
            Get
                Return Interfaces.Enums.FlashMethod.Universal
            End Get
        End Property

        Public Overrides ReadOnly Property Description As String
            Get
                Return "Universal Equilibrium Flash Algorithm"
            End Get
        End Property

        Public Overrides ReadOnly Property Name As String
            Get
                Return "Universal Flash"
            End Get
        End Property

        Public Overrides ReadOnly Property MobileCompatible As Boolean
            Get
                Return False
            End Get
        End Property

        'last time each fail-safe warning was shown, so a flash repeated inside a loop doesn't flood the log
        Private Shared ReadOnly SolidsWarningTimes As New Concurrent.ConcurrentDictionary(Of String, Date)

        ''' <summary>
        ''' Warns when the fail-safe calculation replaces a flash that handles solids, since the result it returns
        ''' doesn't have a solid phase.
        ''' </summary>
        Private Sub WarnSolidsDropped(PP As PropertyPackage, flashType As String, spec As String, ex As Exception, failSafeMode As Integer)

            If flashType <> "SVLE" AndAlso flashType <> "SVLLE" Then Exit Sub
            If failSafeMode < 0 OrElse failSafeMode > 2 Then Exit Sub
            If PP.Flowsheet Is Nothing Then Exit Sub

            Dim tag As String = TryCast(PP.CurrentMaterialStream, Interfaces.ISimulationObject)?.GraphicObject?.Tag
            If tag Is Nothing Then tag = ""

            Dim key = PP.UniqueID & "|" & tag & "|" & spec
            Dim last As Date
            If SolidsWarningTimes.TryGetValue(key, last) AndAlso (Date.Now - last).TotalSeconds < 10.0 Then Exit Sub
            SolidsWarningTimes(key) = Date.Now

            PP.Flowsheet.ShowMessage(String.Format("{0}{1} flash with solids failed ({2}). The fail-safe calculation doesn't handle solids, so the result doesn't have a solid phase. Set the fail-safe mode of the property package to 'None' to get the error instead.",
                                                   If(tag <> "", tag & ": ", ""), spec, ex?.Message), Interfaces.IFlowsheet.MessageType.Warning)

        End Sub

        ''' <summary>
        ''' Largest difference between the feed and the phases of a PT flash result put back together (mole
        ''' fractions), the measure of the balance check of the property package. NaN for a broken result.
        ''' </summary>
        Private Shared Function PTResultBalanceError(Vz As Double(), result As Object()) As Double
            If result Is Nothing OrElse result.Length < 9 Then Return 0.0
            Dim maxdev As Double = 0.0
            For i As Integer = 0 To Vz.Length - 1
                Dim s As Double = 0.0
                For Each ph In {New Integer() {0, 2}, New Integer() {1, 3}, New Integer() {5, 6}, New Integer() {7, 8}}
                    Dim f As Double = Convert.ToDouble(result(ph(0)))
                    Dim w As Double() = TryCast(result(ph(1)), Double())
                    If f <> 0.0 AndAlso w IsNot Nothing AndAlso w.Length = Vz.Length Then s += f * w(i)
                Next
                If Double.IsNaN(s) Then Return Double.NaN
                maxdev = Math.Max(maxdev, Math.Abs(s - Vz(i)))
            Next
            Return maxdev
        End Function

        Public Overrides Function Flash_PT(Vz() As Double, P As Double, T As Double, PP As PropertyPackage, Optional ReuseKI As Boolean = False, Optional PrevKi() As Double = Nothing) As Object

            If Vz.HasNaN() Or Vz.HasInf() Then
                Throw New Exception(String.Format(PP.Flowsheet.GetTranslatedString("Tried to calculate equilibrium with invalid mixture composition: {0}"), Vz.ToArrayString()))
            End If

            If Double.IsNaN(P) Or Double.IsInfinity(P) Or P < 0 Then
                Throw New Exception(String.Format(PP.Flowsheet.GetTranslatedString("Tried to calculate equilibrium with invalid pressure: {0} Pa"), P))
            End If

            If Double.IsNaN(T) Or Double.IsInfinity(T) Or T < 0 Then
                Throw New Exception(String.Format(PP.Flowsheet.GetTranslatedString("Tried to calculate equilibrium with invalid temperature: {0} K"), T))
            End If

            If UserDefinedFlash IsNot Nothing AndAlso UserDefinedFlash.PTFlash IsNot Nothing Then
                Dim result_o = UserDefinedFlash.Flash_PT(Vz, P, T, PP, ReuseKI, PrevKi)
                Return result_o
            End If

            Dim Flashtype As String = FlashSettings(FlashSetting.ForceEquilibriumCalculationType)

            Dim UseIO As Boolean = FlashSettings(FlashSetting.UseIOFlash)

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()
            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PT", Name & " (PT Flash)", "Pressure-Temperature Flash Algorithm Routine", True)

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))
            IObj?.Paragraphs.Add(String.Format("Temperature: {0} K", T))
            IObj?.Paragraphs.Add(String.Format("Pressure: {0} Pa", P))
            IObj?.Paragraphs.Add(String.Format("Components: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Flash Settings: {0}", Flashtype))

            If ReuseKI Then
                IObj?.Paragraphs.Add("Reuse Ki's: true")
                IObj?.Paragraphs.Add(String.Format("Previous Ki's: {0}", PrevKi.ToMathArrayString))
            End If

            If Flashtype = "Default" Then
                IObj?.Paragraphs.Add("<hr><b>Perform Phase Heuristics Test to decide on suitable algorithm.</b>")
                Dim hres = PerformHeuristicsTest(Vz, T, P, PP)

                'chech possible phases to decide on suitable flash algorithm
                If PP.EffectiveForcedSolids(Vz).Count > 0 Then
                    Flashtype = "SVLLE"
                    IObj?.Paragraphs.Add("Heuristics Result: Solid + Liquid Phase Split")
                ElseIf hres.SolidPhase Then
                    If hres.LiquidPhaseSplit Then
                        Flashtype = "SVLLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Solid + Liquid Phase Split")
                    Else
                        Flashtype = "SVLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Solid")
                    End If
                Else
                    If hres.LiquidPhaseSplit Then
                        Flashtype = "VLLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Liquid Phase Split")
                    Else
                        Flashtype = "VLE"
                        IObj?.Paragraphs.Add("Heuristics Result: There Isn't a Solid Phase or a Liquid Phase Split")
                    End If
                End If
            End If

            Dim result As Object() = Nothing

            Dim ex1 As Exception = Nothing
            Dim haderror As Boolean = False

            Try
                Select Case Flashtype
                    Case "NoFlash"
                        IObj?.Paragraphs.Add("Selected Flash Algorithm: NoFlash")
                        result = NoFlash_PT(Vz, P, T, PP, False, Nothing)
                    Case "VLE"
                        IObj?.Paragraphs.Add("Selected Flash Algorithm: VLE")
                        If Not UseIO Then
                            If FlashSettings(FlashSetting.NestedLoops_v2) Then
                                Dim nl = New NestedLoops2
                                nl.FlashSettings = FlashSettings
                                result = nl.Flash_PT(Vz, P, T, PP, False, Nothing)
                            Else
                                Dim nl = New NestedLoops
                                nl.FlashSettings = FlashSettings
                                result = nl.Flash_PT(Vz, P, T, PP, False, Nothing)
                            End If
                        Else
                            Dim io = New BostonBrittInsideOut
                            io.FlashSettings = FlashSettings
                            result = io.Flash_PT(Vz, P, T, PP, False, Nothing)
                        End If
                    Case "VLLE"
                        If FlashSettings(FlashSetting.ImmiscibleWaterOption) = True Or
                            (PP.ImmiscibleLiquids.Count = 1 AndAlso PP.ImmiscibleLiquids(0) = "Water") Then
                            IObj?.Paragraphs.Add("Selected Flash Algorithm: VLLE - Immiscible Water")
                            Dim imm As New NestedLoopsImmiscible With {.FlashSettings = FlashSettings}
                            result = imm.Flash_PT(Vz, P, T, PP, False, Nothing)
                        Else
                            If Not UseIO Then
                                IObj?.Paragraphs.Add("Selected Flash Algorithm: VLLE")
                                Dim nl = New NestedLoops3PV3
                                nl.FlashSettings = FlashSettings
                                result = nl.Flash_PT(Vz, P, T, PP, False, Nothing)
                            Else
                                Dim io = New BostonFournierInsideOut3P
                                io.FlashSettings = FlashSettings
                                result = io.Flash_PT(Vz, P, T, PP, False, Nothing)
                            End If
                        End If
                    Case "SVLE"
                        IObj?.Paragraphs.Add("Selected Flash Algorithm: SVLE")
                        Dim nl As New NestedLoopsSLE
                        nl.FlashSettings = FlashSettings
                        result = nl.Flash_PT(Vz, P, T, PP, False, Nothing)
                    Case "SVLLE"
                        IObj?.Paragraphs.Add("Selected Flash Algorithm: SVLLE")
                        Dim nl As New NestedLoopsSVLLE
                        nl.FlashSettings = FlashSettings
                        result = nl.Flash_PT(Vz, P, T, PP, False, Nothing)
                End Select
            Catch ex As Exception
                ex1 = ex
                haderror = True
            End Try

            'The vapour-liquid flash can stop on a split whose phases do not add up to the feed when a second liquid
            'moves between the phases from one iteration to the next (two carbon pseudo-compounds with different
            'equation-of-state parameters beside O2, CO and CO2 at 1366 K), a liquid split that the name-based
            'heuristics above do not recognise. Such a result fails the balance check of the property package, so
            'the three-phase flash, which starts from that split, is tried first and kept when its phases add up.
            If Not haderror AndAlso Flashtype = "VLE" AndAlso Not UseIO AndAlso
                (PP.PackageType = PackageType.EOS OrElse PP.PackageType = PackageType.CorrespondingStates OrElse PP.PackageType = PackageType.ChaoSeader OrElse
                 PP.PackageType = PackageType.ActivityCoefficient OrElse PP.PackageType = PackageType.VaporPressure) AndAlso
                Not PTResultBalanceError(Vz, result) <= 0.001 Then
                Try
                    IObj?.Paragraphs.Add("The VLE result does not add up to the feed. Trying VLLE.")
                    Dim nl3 = New NestedLoops3PV3
                    nl3.FlashSettings = FlashSettings
                    Dim result3 As Object() = nl3.Flash_PT(Vz, P, T, PP, False, Nothing)
                    If PTResultBalanceError(Vz, result3) <= 0.001 Then result = result3
                Catch ex3 As Exception
                End Try
            End If

            If haderror Then

                Dim FSMethod As Integer = FlashSettings(FlashSetting.FailSafeCalculationMode)

                WarnSolidsDropped(PP, Flashtype, "PT", ex1, FSMethod)

                Select Case FSMethod

                    Case 0 'Rigorous VLE

                        'PP.Flowsheet?.ShowMessage("Rigorous flash failed. Trying VLE with the same property package.", Interfaces.IFlowsheet.MessageType.Warning)

                        IObj?.Paragraphs.Add("Selected Fail-Safe Flash Algorithm: Rigorous VLE")

                        Dim nl = New NestedLoops
                        nl.FlashSettings = FlashSettings
                        result = nl.Flash_PT(Vz, P, T, PP, False, Nothing)

                    Case 1 'Ideal VLE

                        'PP.Flowsheet?.ShowMessage("Rigorous flash failed. Trying VLE with ideal model.", Interfaces.IFlowsheet.MessageType.Warning)

                        IObj?.Paragraphs.Add("Selected Fail-Safe Flash Algorithm: Ideal VLE")

                        Using IPP As New RaoultPropertyPackage()

                            IPP.CurrentMaterialStream = PP.CurrentMaterialStream
                            Dim nl = New NestedLoops
                            nl.FlashSettings = FlashSettings
                            result = nl.Flash_PT(Vz, P, T, IPP, False, Nothing)

                        End Using

                    Case 2 'NoFlash

                        'PP.Flowsheet?.ShowMessage("Rigorous flash failed. No equilibrium will be calculated.", Interfaces.IFlowsheet.MessageType.Warning)

                        IObj?.Paragraphs.Add("Selected Fail-Safe Flash Algorithm: NoFlash")
                        result = NoFlash_PT(Vz, P, T, PP, False, Nothing)

                    Case 3 'None

                        Throw ex1

                End Select

            End If

            IObj?.Close()

            Return result

        End Function

        Public Overrides Function Flash_PH(ByVal Vz As Double(), ByVal P As Double, ByVal H As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            If Vz.HasNaN() Or Vz.HasInf() Then
                Throw New Exception(String.Format(PP.Flowsheet.GetTranslatedString("Tried to calculate equilibrium with invalid mixture composition: {0}"), Vz.ToArrayString()))
            End If

            If Double.IsNaN(P) Or Double.IsInfinity(P) Or P < 0 Then
                Throw New Exception(String.Format(PP.Flowsheet.GetTranslatedString("Tried to calculate equilibrium with invalid pressure: {0} Pa"), P))
            End If

            If Double.IsNaN(H) Or Double.IsInfinity(H) Then
                Throw New Exception(String.Format(PP.Flowsheet.GetTranslatedString("Tried to calculate equilibrium with invalid enthalpy: {0} kJ/kg"), H))
            End If

            If UserDefinedFlash IsNot Nothing AndAlso UserDefinedFlash.PHFlash IsNot Nothing Then
                Dim result_o = UserDefinedFlash.Flash_PH(Vz, P, H, Tref, PP, ReuseKI, PrevKi)
                Return result_o
            End If

            Dim Flashtype As String = FlashSettings(FlashSetting.ForceEquilibriumCalculationType)

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()
            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PH", Name & " (PH Flash)", "Pressure-Enthalpy Flash Algorithm Routine", True)

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))
            IObj?.Paragraphs.Add(String.Format("Pressure: {0} Pa", P))
            IObj?.Paragraphs.Add(String.Format("Enthalpy: {0} kJ/kg", H))
            IObj?.Paragraphs.Add(String.Format("Components: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Flash Settings: {0}", Flashtype))

            If Flashtype = "Default" Then
                IObj?.Paragraphs.Add("<hr><b>Perform Phase Heuristics Test to decide on suitable algorithm.</b>")
                Dim hres = PerformHeuristicsTest(Vz, Tref, P, PP)

                'chech possible phases to decide on suitable flash algorithm
                If PP.EffectiveForcedSolids(Vz).Count > 0 Then
                    Flashtype = "SVLLE"
                    IObj?.Paragraphs.Add("Heuristics Result: Solid + Liquid Phase Split")
                ElseIf hres.SolidPhase Then
                    If hres.LiquidPhaseSplit Then
                        Flashtype = "SVLLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Solid + Liquid Phase Split")
                    Else
                        Flashtype = "SVLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Solid")
                    End If
                Else
                    If hres.LiquidPhaseSplit Then
                        Flashtype = "VLLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Liquid Phase Split")
                    Else
                        Flashtype = "VLE"
                        IObj?.Paragraphs.Add("Heuristics Result: There Isn't a Solid Phase or a Liquid Phase Split")
                    End If
                End If
            End If

            Dim result As Object = Nothing

            Dim UseIO As Boolean = FlashSettings(FlashSetting.UseIOFlash)

            Dim ex1 As Exception = Nothing
            Dim haderror As Boolean = False

            Try
                Select Case Flashtype
                    Case "NoFlash"
                        IObj?.Paragraphs.Add("Selected Flash Algorithm: NoFlash")
                        Dim nl = New NestedLoops
                        nl.FlashSettings = FlashSettings
                        nl.PTFlashFunction = AddressOf NoFlash_PT
                        result = nl.Flash_PH(Vz, P, H, Tref, PP, False, Nothing)
                    Case "VLE", "SVLE", "SVLLE"
                        If FlashSettings(FlashSetting.NestedLoops_v2) Then
                            IObj?.Paragraphs.Add("Selected Flash Algorithm: VLE")
                            Dim nl = New NestedLoops2
                            nl.FlashSettings = FlashSettings
                            nl.PTFlashFunction = AddressOf Flash_PT
                            result = nl.Flash_PH(Vz, P, H, Tref, PP, False, Nothing)
                        Else
                            IObj?.Paragraphs.Add("Selected Flash Algorithm: VLE")
                            Dim nl = New NestedLoops
                            nl.FlashSettings = FlashSettings
                            nl.PTFlashFunction = AddressOf Flash_PT
                            result = nl.Flash_PH(Vz, P, H, Tref, PP, False, Nothing)
                        End If
                    Case "VLLE"
                        If Not FlashSettings(FlashSetting.ImmiscibleWaterOption) = True Then
                            If Not UseIO Then
                                IObj?.Paragraphs.Add("Selected Flash Algorithm: VLLE")
                                Dim nl = New NestedLoops3PV3
                                nl.FlashSettings = FlashSettings
                                result = nl.Flash_PH(Vz, P, H, Tref, PP, False, Nothing)
                            Else
                                Dim io = New BostonFournierInsideOut3P
                                io.FlashSettings = FlashSettings
                                result = io.Flash_PH(Vz, P, H, Tref, PP, False, Nothing)
                            End If
                        Else
                            IObj?.Paragraphs.Add("Selected Flash Algorithm: VLLE - Immiscible Water")
                            Dim imm As New NestedLoopsImmiscible With {.FlashSettings = FlashSettings}
                            result = imm.Flash_PH(Vz, P, H, Tref, PP, False, Nothing)
                        End If
                End Select
            Catch ex As Exception
                ex1 = ex
                haderror = True
            End Try

            ' A sub-algorithm can return without throwing yet leave the temperature unconverged (NaN),
            ' which then surfaces far away as an unrelated property-calculation error. Treat an invalid
            ' temperature as a failure so the fail-safe path runs.
            If Not haderror AndAlso result IsNot Nothing Then
                Dim Tconv As Double = Convert.ToDouble(DirectCast(result, Object())(4))
                If Double.IsNaN(Tconv) OrElse Double.IsInfinity(Tconv) OrElse Tconv <= 0.0 Then
                    ex1 = New Exception("PH flash did not converge on a valid temperature.")
                    haderror = True
                End If
            End If

            If haderror Then

                Dim FSMethod As Integer = FlashSettings(FlashSetting.FailSafeCalculationMode)

                WarnSolidsDropped(PP, Flashtype, "PH", ex1, FSMethod)

                Select Case FSMethod

                    Case 0 'Rigorous VLE

                        'PP.Flowsheet?.ShowMessage("Rigorous flash failed. Trying VLE with the same property package.", Interfaces.IFlowsheet.MessageType.Warning)

                        IObj?.Paragraphs.Add("Selected Fail-Safe Flash Algorithm: Rigorous VLE")

                        Dim nl = New NestedLoops
                        nl.FlashSettings = FlashSettings
                        result = nl.Flash_PH(Vz, P, H, Tref, PP, False, Nothing)

                    Case 1 'Ideal VLE

                        'PP.Flowsheet?.ShowMessage("Rigorous flash failed. Trying VLE with ideal model.", Interfaces.IFlowsheet.MessageType.Warning)

                        IObj?.Paragraphs.Add("Selected Fail-Safe Flash Algorithm: Ideal VLE")

                        Using IPP As New RaoultPropertyPackage()

                            IPP.CurrentMaterialStream = PP.CurrentMaterialStream
                            Dim nl = New NestedLoops
                            nl.FlashSettings = FlashSettings
                            result = nl.Flash_PH(Vz, P, H, Tref, IPP, False, Nothing)

                        End Using

                    Case 2 'NoFlash

                        'PP.Flowsheet?.ShowMessage("Rigorous flash failed. No equilibrium will be calculated.", Interfaces.IFlowsheet.MessageType.Warning)

                        IObj?.Paragraphs.Add("Selected Fail-Safe Flash Algorithm: NoFlash")
                        Dim nl = New NestedLoops
                        nl.FlashSettings = FlashSettings
                        result = nl.Flash_PH(Vz, P, H, Tref, PP, False, Nothing)

                    Case 3 'None

                        Throw ex1

                End Select

            End If

            IObj?.Close()

            Return result

        End Function

        Public Overrides Function Flash_PS(ByVal Vz As Double(), ByVal P As Double, ByVal S As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            If Vz.HasNaN() Or Vz.HasInf() Then
                Throw New Exception(String.Format(PP.Flowsheet.GetTranslatedString("Tried to calculate equilibrium with invalid mixture composition: {0}"), Vz.ToArrayString()))
            End If

            If Double.IsNaN(P) Or Double.IsInfinity(P) Or P < 0 Then
                Throw New Exception(String.Format(PP.Flowsheet.GetTranslatedString("Tried to calculate equilibrium with invalid pressure: {0} Pa"), P))
            End If

            If Double.IsNaN(S) Or Double.IsInfinity(S) Then
                Throw New Exception(String.Format(PP.Flowsheet.GetTranslatedString("Tried to calculate equilibrium with invalid entropy: {0} kJ/[kg.K]"), S))
            End If

            If UserDefinedFlash IsNot Nothing AndAlso UserDefinedFlash.PSFlash IsNot Nothing Then
                Dim result_o = UserDefinedFlash.Flash_PS(Vz, P, S, Tref, PP, ReuseKI, PrevKi)
                Return result_o
            End If

            Dim Flashtype As String = FlashSettings(FlashSetting.ForceEquilibriumCalculationType)

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()
            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PS", Name & " (PS Flash)", "Pressure-Entropy Flash Algorithm Routine", True)

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))
            IObj?.Paragraphs.Add(String.Format("Pressure: {0} Pa", P))
            IObj?.Paragraphs.Add(String.Format("Entropy: {0} kJ/[kg.K]", S))
            IObj?.Paragraphs.Add(String.Format("Components: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Flash Settings: {0}", Flashtype))

            If Flashtype = "Default" Then
                IObj?.Paragraphs.Add("<hr><b>Perform Phase Heuristics Test to decide on suitable algorithm.</b>")
                Dim hres = PerformHeuristicsTest(Vz, Tref, P, PP)

                'chech possible phases to decide on suitable flash algorithm
                If hres.SolidPhase Or PP.EffectiveForcedSolids(Vz).Count > 0 Then
                    If hres.LiquidPhaseSplit Then
                        Flashtype = "SVLLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Solid + Liquid Phase Split")
                    Else
                        Flashtype = "SVLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Solid")
                    End If
                Else
                    If hres.LiquidPhaseSplit Then
                        Flashtype = "VLLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Liquid Phase Split")
                    Else
                        Flashtype = "VLE"
                        IObj?.Paragraphs.Add("Heuristics Result: There Isn't a Solid Phase or a Liquid Phase Split")
                    End If
                End If
            End If

            Dim result As Object = Nothing

            Dim UseIO As Boolean = FlashSettings(FlashSetting.UseIOFlash)

            Select Case Flashtype
                Case "NoFlash"
                    IObj?.Paragraphs.Add("Selected Flash Algorithm: NoFlash")
                    Dim nl = New NestedLoops
                    nl.FlashSettings = FlashSettings
                    nl.PTFlashFunction = AddressOf NoFlash_PT
                    result = nl.Flash_PS(Vz, P, S, Tref, PP, False, Nothing)
                Case "VLE", "SVLE", "SVLLE"
                    If FlashSettings(FlashSetting.NestedLoops_v2) Then
                        IObj?.Paragraphs.Add("Selected Flash Algorithm: VLE")
                        Dim nl = New NestedLoops2
                        nl.FlashSettings = FlashSettings
                        nl.PTFlashFunction = AddressOf Flash_PT
                        result = nl.Flash_PS(Vz, P, S, Tref, PP, False, Nothing)
                    Else
                        IObj?.Paragraphs.Add("Selected Flash Algorithm: VLE")
                        Dim nl = New NestedLoops
                        nl.FlashSettings = FlashSettings
                        nl.PTFlashFunction = AddressOf Flash_PT
                        result = nl.Flash_PS(Vz, P, S, Tref, PP, False, Nothing)
                    End If
                Case "VLLE"
                    If Not FlashSettings(FlashSetting.ImmiscibleWaterOption) = True Then
                        If Not UseIO Then
                            IObj?.Paragraphs.Add("Selected Flash Algorithm: VLLE")
                            Dim nl = New NestedLoops3PV3
                            nl.FlashSettings = FlashSettings
                            result = nl.Flash_PS(Vz, P, S, Tref, PP, False, Nothing)
                        Else
                            Dim io = New BostonFournierInsideOut3P
                            io.FlashSettings = FlashSettings
                            result = io.Flash_PS(Vz, P, S, Tref, PP, False, Nothing)
                        End If
                    Else
                        IObj?.Paragraphs.Add("Selected Flash Algorithm: VLLE - Immiscible Water")
                        Dim imm As New NestedLoopsImmiscible With {.FlashSettings = FlashSettings}
                        result = imm.Flash_PS(Vz, P, S, Tref, PP, False, Nothing)
                    End If
            End Select

            ' PS has no fail-safe path; a sub-algorithm can still return an unconverged (NaN)
            ' temperature without throwing, which then surfaces far away as an unrelated
            ' property-calculation error. Raise a clear error here instead of returning it.
            If result IsNot Nothing Then
                Dim Tconv As Double = Convert.ToDouble(DirectCast(result, Object())(4))
                If Double.IsNaN(Tconv) OrElse Double.IsInfinity(Tconv) OrElse Tconv <= 0.0 Then
                    Throw New Exception("PS flash did not converge on a valid temperature.")
                End If
            End If

            IObj?.Close()

            Return result

        End Function

        Public Overrides Function Flash_PV(Vz() As Double, P As Double, V As Double, Tref As Double, PP As PropertyPackage, Optional ReuseKI As Boolean = False, Optional PrevKi() As Double = Nothing) As Object

            If UserDefinedFlash IsNot Nothing AndAlso UserDefinedFlash.PVFlash IsNot Nothing Then
                Dim result_o = UserDefinedFlash.Flash_PV(Vz, P, V, Tref, PP, ReuseKI, PrevKi)
                Return result_o
            End If

            Dim Flashtype As String = FlashSettings(FlashSetting.ForceEquilibriumCalculationType)

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()
            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PV", Name & " (PV Flash)", "Pressure - Vapor Fraction Flash Algorithm Routine", True)

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))
            IObj?.Paragraphs.Add(String.Format("Pressure: {0} Pa", P))
            IObj?.Paragraphs.Add(String.Format("Vapor Fraction: {0}", V))
            IObj?.Paragraphs.Add(String.Format("Components: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Flash Settings: {0}", Flashtype))

            If Flashtype = "Default" Then
                IObj?.Paragraphs.Add("<hr><b>Perform Phase Heuristics Test to decide on suitable algorithm.</b>")
                Dim hres = PerformHeuristicsTest(Vz, Tref, P, PP)

                'chech possible phases to decide on suitable flash algorithm
                If hres.SolidPhase Or PP.EffectiveForcedSolids(Vz).Count > 0 Then
                    If hres.LiquidPhaseSplit Then
                        Flashtype = "SVLLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Solid + Liquid Phase Split")
                    Else
                        Flashtype = "SVLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Solid")
                    End If
                Else
                    If hres.LiquidPhaseSplit Then
                        Flashtype = "VLLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Liquid Phase Split")
                    Else
                        Flashtype = "VLE"
                        IObj?.Paragraphs.Add("Heuristics Result: There Isn't a Solid Phase or a Liquid Phase Split")
                    End If
                End If
            End If

            Dim result As Object = Nothing

            Dim ex1 As Exception = Nothing
            Dim haderror As Boolean = False

            Try
                Select Case Flashtype
                    Case "NoFlash"
                        IObj?.Paragraphs.Add("Selected Flash Algorithm: NoFlash")
                        result = NoFlash_PV(Vz, P, V, Tref, PP, ReuseKI, PrevKi)
                    Case "VLE"
                        If FlashSettings(FlashSetting.NestedLoops_v2) Then
                            IObj?.Paragraphs.Add("Selected Flash Algorithm: VLE")
                            Dim nl = New NestedLoops2
                            nl.FlashSettings = FlashSettings
                            result = nl.Flash_PV(Vz, P, V, Tref, PP, ReuseKI, PrevKi)
                        Else
                            IObj?.Paragraphs.Add("Selected Flash Algorithm: VLE")
                            Dim nl = New NestedLoops
                            nl.FlashSettings = FlashSettings
                            result = nl.Flash_PV(Vz, P, V, Tref, PP, ReuseKI, PrevKi)
                        End If
                    Case "VLLE"
                        IObj?.Paragraphs.Add("Selected Flash Algorithm: VLLE")
                        Dim nl3 As New NestedLoops3PV3
                        nl3.FlashSettings = FlashSettings
                        result = nl3.Flash_PV(Vz, P, V, Tref, PP, ReuseKI, PrevKi)
                    Case "SVLE"
                        IObj?.Paragraphs.Add("Selected Flash Algorithm: SVLE")
                        Dim nls As New NestedLoopsSLE
                        nls.FlashSettings = FlashSettings
                        result = nls.Flash_PV(Vz, P, V, Tref, PP, ReuseKI, PrevKi)
                    Case "SVLLE"
                        IObj?.Paragraphs.Add("Selected Flash Algorithm: SVLLE")
                        Dim nlsv As New NestedLoopsSVLLE
                        nlsv.FlashSettings = FlashSettings
                        result = nlsv.Flash_PV(Vz, P, V, Tref, PP, ReuseKI, PrevKi)
                End Select
            Catch ex As Exception
                ex1 = ex
                haderror = True
            End Try

            ' A sub-algorithm can return without throwing yet leave the temperature unconverged (NaN):
            ' the caller then feeds that NaN into the property calculation, where it surfaces far away
            ' as an unrelated "cannot calculate the compressibility factor" error. Treat an invalid
            ' temperature as a failure so the fail-safe path runs.
            If Not haderror AndAlso result IsNot Nothing Then
                Dim Tconv As Double = Convert.ToDouble(DirectCast(result, Object())(4))
                If Double.IsNaN(Tconv) OrElse Double.IsInfinity(Tconv) OrElse Tconv <= 0.0 Then
                    ex1 = New Exception("PV flash did not converge on a valid temperature.")
                    haderror = True
                End If
            End If

            If haderror Then

                Dim FSMethod As Integer = FlashSettings(FlashSetting.FailSafeCalculationMode)

                WarnSolidsDropped(PP, Flashtype, "PV", ex1, FSMethod)

                Select Case FSMethod

                    Case 0 'Rigorous VLE

                        IObj?.Paragraphs.Add("Selected Fail-Safe Flash Algorithm: Rigorous VLE")

                        Dim nl = New NestedLoops
                        nl.FlashSettings = FlashSettings
                        result = nl.Flash_PV(Vz, P, V, Tref, PP, ReuseKI, PrevKi)

                    Case 1 'Ideal VLE

                        IObj?.Paragraphs.Add("Selected Fail-Safe Flash Algorithm: Ideal VLE")

                        Using IPP As New RaoultPropertyPackage()

                            IPP.CurrentMaterialStream = PP.CurrentMaterialStream
                            Dim nl = New NestedLoops
                            nl.FlashSettings = FlashSettings
                            result = nl.Flash_PV(Vz, P, V, Tref, IPP, ReuseKI, PrevKi)

                        End Using

                    Case 2 'NoFlash

                        IObj?.Paragraphs.Add("Selected Fail-Safe Flash Algorithm: NoFlash")
                        result = NoFlash_PV(Vz, P, V, Tref, PP, ReuseKI, PrevKi)

                    Case 3 'None

                        Throw ex1

                End Select

            End If

            If V >= 1.0 - 0.000000001 Then result = StableDewPoint(Vz, P, V, PP, result)

            IObj?.Close()

            Return result

        End Function

        ''' <summary>
        ''' Returns the dew point whose incipient liquid is the stable one.
        ''' </summary>
        ''' <remarks>
        ''' A dew point is the highest temperature at which liquid appears, and in a partially
        ''' miscible system the dew equation has one root per liquid branch. Successive
        ''' substitution settles on whichever branch the iteration reaches, and on benzene and
        ''' water at one atmosphere it reached the benzene-rich one: seven kelvin below the true
        ''' dew point, and below the heteroazeotropic temperature, which no vapour of that
        ''' composition can be at. That is the crossing users see in the binary envelope, where
        ''' the dew curve dips under the bubble line either side of the azeotrope.
        '''
        ''' Both roots satisfy the dew equation; what separates them is that the liquid of the
        ''' lower one is not stable. So the test is the ordinary stability test, and when it
        ''' fails, the composition it hands back seeds the K values of the other branch.
        ''' </remarks>
        Private Function StableDewPoint(Vz() As Double, P As Double, V As Double,
                                        PP As PropertyPackage, result As Object) As Object

            Try

                If PP.AUX_IS_SINGLECOMP(Vz) Then Return result

                Dim T = Convert.ToDouble(DirectCast(result, Object())(4))
                Dim Vx = DirectCast(DirectCast(result, Object())(2), Double())

                If Double.IsNaN(T) Then Return result

                Dim Tc = PP.RET_VTC()

                If Convert.ToBoolean(DirectCast(StabTest(T, P, Vx, Tc, PP), Object())(0)) Then Return result

                For Each alternative In StabTest2(T, P, Vx, Tc, PP)

                    Dim Ki = PP.RET_NullVector()

                    For i As Integer = 0 To Vz.Length - 1
                        Ki(i) = Vz(i) / Math.Max(alternative(i), 0.000000000000000000000000000001)
                    Next

                    Try
                        ' A dew point has one incipient liquid whatever the system does further
                        ' in, so this is a two-phase calculation however the feed was routed.
                        Dim nl As New NestedLoops
                        nl.FlashSettings = FlashSettings

                        Dim other = nl.Flash_PV(Vz, P, V, T, PP, True, Ki)
                        Dim Tother = Convert.ToDouble(DirectCast(other, Object())(4))

                        If Not Double.IsNaN(Tother) AndAlso Tother > T Then Return other

                    Catch ex As Exception
                    End Try

                Next

            Catch ex As Exception
            End Try

            Return result

        End Function

        Public Overrides Function Flash_TV(Vz() As Double, T As Double, V As Double, Pref As Double, PP As PropertyPackage, Optional ReuseKI As Boolean = False, Optional PrevKi() As Double = Nothing) As Object

            If UserDefinedFlash IsNot Nothing AndAlso UserDefinedFlash.TVFlash IsNot Nothing Then
                Dim result_o = UserDefinedFlash.Flash_TV(Vz, T, V, Pref, PP, ReuseKI, PrevKi)
                Return result_o
            End If

            Dim Flashtype As String = FlashSettings(FlashSetting.ForceEquilibriumCalculationType)

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()
            Inspector.Host.CheckAndAdd(IObj, "", "Flash_TV", Name & " (TV Flash)", "Temperature - Vapor Fraction Flash Algorithm Routine", True)

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))
            IObj?.Paragraphs.Add(String.Format("Temperature: {0} K", T))
            IObj?.Paragraphs.Add(String.Format("Vapor Fraction: {0}", V))
            IObj?.Paragraphs.Add(String.Format("Components: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Flash Settings: {0}", Flashtype))

            If Flashtype = "Default" Then
                Dim hres = PerformHeuristicsTest(Vz, T, Pref, PP)

                'chech possible phases to decide on suitable flash algorithm
                If hres.SolidPhase Or PP.EffectiveForcedSolids(Vz).Count > 0 Then
                    If hres.LiquidPhaseSplit Then
                        Flashtype = "SVLLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Solid + Liquid Phase Split")
                    Else
                        Flashtype = "SVLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Solid")
                    End If
                Else
                    If hres.LiquidPhaseSplit Then
                        Flashtype = "VLLE"
                        IObj?.Paragraphs.Add("Heuristics Result: Liquid Phase Split")
                    Else
                        Flashtype = "VLE"
                        IObj?.Paragraphs.Add("Heuristics Result: There Isn't a Solid Phase or a Liquid Phase Split")
                    End If
                End If
            End If

            Dim result As Object = Nothing

            Select Case Flashtype
                Case "NoFlash"
                    IObj?.Paragraphs.Add("Selected Flash Algorithm: NoFlash")
                    result = NoFlash_TV(Vz, T, V, Pref, PP, ReuseKI, PrevKi)
                Case "VLE"
                    If FlashSettings(FlashSetting.NestedLoops_v2) Then
                        IObj?.Paragraphs.Add("Selected Flash Algorithm: VLE")
                        Dim nl As New NestedLoops2
                        nl.FlashSettings = FlashSettings
                        result = nl.Flash_TV(Vz, T, V, Pref, PP, ReuseKI, PrevKi)
                    Else
                        IObj?.Paragraphs.Add("Selected Flash Algorithm: VLE")
                        Dim nl As New NestedLoops
                        nl.FlashSettings = FlashSettings
                        result = nl.Flash_TV(Vz, T, V, Pref, PP, ReuseKI, PrevKi)
                    End If
                Case "VLLE"
                    IObj?.Paragraphs.Add("Selected Flash Algorithm: VLLE")
                    Dim nl3 As New NestedLoops3PV3
                    nl3.FlashSettings = FlashSettings
                    result = nl3.Flash_TV(Vz, T, V, Pref, PP, ReuseKI, PrevKi)
                Case "SVLE"
                    IObj?.Paragraphs.Add("Selected Flash Algorithm: SVLE")
                    Dim nls As New NestedLoopsSLE
                    nls.FlashSettings = FlashSettings
                    result = nls.Flash_TV(Vz, T, V, Pref, PP, ReuseKI, PrevKi)
                Case "SVLLE"
                    IObj?.Paragraphs.Add("Selected Flash Algorithm: SVLLE")
                    Dim nlsv As New NestedLoopsSVLLE
                    nlsv.FlashSettings = FlashSettings
                    result = nlsv.Flash_TV(Vz, T, V, Pref, PP, ReuseKI, PrevKi)
            End Select

            IObj?.Close()

            Return result

        End Function

        Public Function NoFlash_PT(ByVal Vz As Double(), ByVal P As Double, ByVal T As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim i, n, ecount As Integer
            Dim L, V, S As Double

            n = Vz.Length - 1

            Dim Vn(n) As String, Vx(n), Vy(n), Vp(n), Vtf(n), Ki(n), Vs(n) As Double
            Dim Vsolid(n) As Boolean

            Vp = PP.RET_VPVAP(T)
            Vtf = PP.RET_VTF()
            Vn = PP.RET_VNAMES()

            Ki = Vp.MultiplyConstY(1 / P)

            Dim Vprops = PP.DW_GetConstantProperties()

            For i = 0 To n
                If Vtf(i) > T Or Vprops(i).IsSolid Or PP.EffectiveForcedSolids(Vz).Contains(Vn(i)) Then
                    Vsolid(i) = True
                    Ki(i) = 0.0
                End If
            Next

            For i = 0 To n
                If Vsolid(i) Then
                    Vs(i) = Vz(i)
                Else
                    If Vp(i) < P Then
                        Vx(i) = Vz(i)
                    Else
                        Vy(i) = Vz(i)
                    End If
                End If
            Next

            S = Vs.Sum
            L = Vx.Sum
            V = Vy.Sum

            If S > 0 Then Vs = Vs.NormalizeY()
            If V > 0 Then Vy = Vy.NormalizeY()
            If L > 0 Then Vx = Vx.NormalizeY()

            Return New Object() {L, V, Vx, Vy, ecount, 0.0#, PP.RET_NullVector, S, Vs, Ki}

        End Function

        Public Function NoFlash_PV(Vz() As Double, P As Double, V As Double, Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim i, n, ecount As Integer
            Dim L, S, T As Double

            n = Vz.Length - 1

            Dim Vn(n) As String, Vx(n), Vy(n), Vp(n), Vts(n), Vtf(n), Ki(n), Vs(n) As Double
            Dim Vsolid(n) As Boolean

            Dim Vprops = PP.DW_GetConstantProperties()

            Vtf = PP.RET_VTF()
            Vn = PP.RET_VNAMES()

            For i = 0 To n
                If Vtf(i) > T Or Vprops(i).IsSolid Or PP.EffectiveForcedSolids(Vz).Contains(Vn(i)) Then
                    Vsolid(i) = True
                    Ki(i) = 0.0
                End If
            Next

            If Tref = 0.0# Then
                i = 0
                Do
                    If Not Vsolid(i) Then
                        Tref += Vz(i) * PP.AUX_TSATi(P, i)
                    End If
                    i += 1
                Loop Until i = n + 1
            End If

            T = Tref

            Vp = PP.RET_VPVAP(T)

            Ki = Vp.MultiplyConstY(1 / P)

            For i = 0 To n
                If Vsolid(i) Then
                    Vs(i) = Vz(i)
                Else
                    If Vp(i) < P Then
                        Vx(i) = Vz(i)
                    Else
                        Vy(i) = Vz(i)
                    End If
                End If
            Next

            S = Vs.Sum
            L = Vx.Sum
            V = Vy.Sum

            If S > 0 Then Vs = Vs.NormalizeY()
            If V > 0 Then Vy = Vy.NormalizeY()
            If L > 0 Then Vx = Vx.NormalizeY()

            Return New Object() {L, V, Vx, Vy, T, ecount, Ki, 0.0#, PP.RET_NullVector, S, Vs}

        End Function

        Public Function NoFlash_TV(Vz() As Double, T As Double, V As Double, Pref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim i, n, ecount As Integer
            Dim L, S, P As Double

            n = Vz.Length - 1

            Dim Vn(n) As String, Vx(n), Vy(n), Vp(n), Vts(n), Vtf(n), Ki(n), Vs(n) As Double
            Dim Vsolid(n) As Boolean

            Dim Vprops = PP.DW_GetConstantProperties()

            Vtf = PP.RET_VTF()
            Vn = PP.RET_VNAMES()

            For i = 0 To n
                If Vtf(i) > T Or Vprops(i).IsSolid Or PP.EffectiveForcedSolids(Vz).Contains(Vn(i)) Then
                    Vsolid(i) = True
                    Ki(i) = 0.0
                End If
            Next

            If Pref = 0.0# Then
                i = 0
                Do
                    If Not Vsolid(i) Then
                        Pref += Vz(i) * PP.AUX_PVAPi(i, T)
                    End If
                    i += 1
                Loop Until i = n + 1
            End If

            P = Pref

            Vp = PP.RET_VPVAP(T)

            Ki = Vp.MultiplyConstY(1 / P)

            For i = 0 To n
                If Vsolid(i) Then
                    Vs(i) = Vz(i)
                Else
                    If Vp(i) < P Then
                        Vx(i) = Vz(i)
                    Else
                        Vy(i) = Vz(i)
                    End If
                End If
            Next

            S = Vs.Sum
            L = Vx.Sum
            V = Vy.Sum

            If S > 0 Then Vs = Vs.NormalizeY()
            If V > 0 Then Vy = Vy.NormalizeY()
            If L > 0 Then Vx = Vx.NormalizeY()

            Return New Object() {L, V, Vx, Vy, P, ecount, Ki, 0.0#, PP.RET_NullVector, S, Vs}

        End Function

    End Class

End Namespace



