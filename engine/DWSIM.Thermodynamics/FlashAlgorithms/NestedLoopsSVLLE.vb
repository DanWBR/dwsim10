'    DWSIM Nested Loops Global Flash Algorithm (SVLLE)
'    Copyright 2018 Daniel Wagner O. de Medeiros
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
Imports DWSIM.Localization

Namespace PropertyPackages.Auxiliary.FlashAlgorithms

    Public Class NestedLoopsSVLLE

        Inherits FlashAlgorithm

        Dim nl1 As New NestedLoops
        Dim nl2 As New NestedLoops3PV3
        Dim nl3 As New NestedLoopsSLE With {.SolidSolution = False}

        Public Sub New()
            MyBase.New
            Order = 0
        End Sub
        Public Sub ClearEstimates()
            nl2?.ClearEstimates()
        End Sub

        Public Overrides ReadOnly Property AlgoType As Interfaces.Enums.FlashMethod
            Get
                Return Interfaces.Enums.FlashMethod.Nested_Loops_SVLLE
            End Get
        End Property

        Public Overrides ReadOnly Property Description As String
            Get
                Return "Global Equilibrium Flash Algorithm, can calculate equilibria between one solid, one vapor and two liquid phases (SVLLE)."
            End Get
        End Property

        Public Overrides ReadOnly Property Name As String
            Get
                Return "Nested Loops SVLLE"
            End Get
        End Property

        Public Overrides ReadOnly Property MobileCompatible As Boolean
            Get
                Return False
            End Get
        End Property

        Public Overrides Function Flash_PT(Vz() As Double, P As Double, T As Double, PP As PropertyPackage, Optional ReuseKI As Boolean = False, Optional PrevKi() As Double = Nothing) As Object

            nl1.FlashSettings = FlashSettings
            nl2.FlashSettings = FlashSettings

            Dim d1, d2 As Date, dt As TimeSpan

            d1 = Date.Now

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PT", Name & " (PT Flash)", "Pressure-Temperature Flash Algorithm Routine", True)

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))

            IObj?.Paragraphs.Add(String.Format("Temperature: {0} K", T))
            IObj?.Paragraphs.Add(String.Format("Pressure: {0} Pa", P))
            IObj?.Paragraphs.Add(String.Format("Compounds: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz.ToMathArrayString))

            Dim V, L1, L2, S, Vy(), Vx1(), Vx2(), Vs() As Double

            Dim result As Object

            Dim names = PP.RET_VNAMES

            Dim n = Vz.Length - 1

            'the fluid part of the feed: the whole feed, or the feed without the forced solids
            Dim Vfluid As Double() = Vz

            If PP.EffectiveForcedSolids(Vz).Count > 0 Then

                'we have forced solids

                Dim Vzns As Double() = Vz.Clone
                Vs = PP.RET_NullVector
                For Each item In PP.EffectiveForcedSolids(Vz)
                    Dim index = names.ToList.IndexOf(item)
                    Vs(index) = Vz(index)
                    Vzns(index) = 0.0
                Next
                S = Vs.Sum
                Vzns = Vzns.NormalizeY
                Vs = Vs.NormalizeY
                Vfluid = Vzns

                IObj?.SetCurrent

                result = nl1.Flash_PT(Vzns, P, T, PP)

                L1 = result(0) * (1 - S)
                V = result(1) * (1 - S)
                Vx1 = result(2)
                Vy = result(3)
                L2 = result(5) * (1 - S)
                Vx2 = result(6)

            Else

                result = nl1.Flash_PT(Vz, P, T, PP)

                L1 = result(0)
                V = result(1)
                Vx1 = result(2)
                Vy = result(3)
                L2 = result(5)
                Vx2 = result(6)

            End If

            If L1 > 0.001 Then

                IObj?.SetCurrent

                Dim nonsolids = Vz.Count - PP.EffectiveForcedSolids(Vz).Count

                If nonsolids > 1 Then

                    Dim lps = GetPhaseSplitEstimates(T, P, L1, Vx1, PP)

                    L1 = lps(0)
                    Vx1 = lps(1)
                    L2 = lps(2)
                    Vx2 = lps(3)

                    If L2 > 0.0 Then

                        'the three-phase flash works on the fluid part alone, with phase fractions of that part
                        Dim twophase As Object = result
                        Try
                            result = nl2.Flash_PT_3P(Vfluid, V / (1 - S), L1 / (1 - S), L2 / (1 - S), Vy, Vx1, Vx2, P, T, PP)
                        Catch ex As OperationCanceledException
                            Throw
                        Catch ex As Exception
                            ' The liquid at this point still holds everything that will crystallize. Supersaturated in a
                            ' solid, it is outside the range a model was fitted for, and the search for two liquids there
                            ' can fail to converge. The two-phase result is kept, and the solids are precipitated from
                            ' its liquid below; failing here sent the whole flash to the fallback, which drops the solids.
                            result = twophase
                        End Try

                    End If

                    IObj?.SetCurrent

                    L1 = result(0) * (1 - S)
                    V = result(1) * (1 - S)
                    Vx1 = result(2)
                    Vy = result(3)
                    L2 = result(5) * (1 - S)
                    Vx2 = result(6)

                    If L1 = 0.0 And L2 > 0.0 Then
                        L1 = L2
                        L2 = 0.0
                        Vx1 = Vx2
                        Vx2 = PP.RET_NullVector
                    End If

                End If

                IObj?.SetCurrent

                If L2 > 0.0 AndAlso L1 > 0.0 Then
                    ' a split into two liquids of the same composition is a single liquid
                    Dim apart As Double = 0.0
                    For i As Integer = 0 To n
                        apart += Math.Abs(Vx1(i) - Vx2(i))
                    Next
                    If apart < 0.02 Then
                        L1 += L2
                        L2 = 0.0
                        Vx2 = PP.RET_NullVector
                    End If
                End If

                If L2 = 0.0 AndAlso PP.EffectiveForcedSolids(Vz).Count = 0 AndAlso PP.RET_VTF.SumY > 0.0 Then

                    ' One liquid only. Precipitating the solids changes the liquid, and with it how much of it
                    ' vaporises: the solid-liquid-vapour flash alternates the two steps until both hold. A single
                    ' pass of each left a wet cake under vacuum as a liquid and a solid, without any vapour.
                    nl3.FlashSettings = FlashSettings
                    result = nl3.Flash_PT(Vz, P, T, PP)
                    L1 = result(0)
                    V = result(1)
                    Vx1 = result(2)
                    Vy = result(3)
                    S = result(7)
                    Vs = result(8)

                ElseIf L2 = 0.0 AndAlso PP.EffectiveForcedSolids(Vz).Count > 0 AndAlso S < 1.0 AndAlso PP.RET_VTF.SumY > 0.0 Then
                    ' One liquid next to forced solids. What crystallizes from that liquid changes it, and with it how much
                    ' of it vaporises, so the fluid part goes through the solid-liquid-vapour flash that alternates the two
                    ' steps (as above), and the forced solids are added back. A single pass left the liquid above its
                    ' boiling point: a sugar syrup boiling under vacuum came out with a water fugacity 1.23 times the pressure.
                    Dim S0 As Double = S
                    Dim Vs0 As Double() = Vs
                    nl3.FlashSettings = FlashSettings
                    result = nl3.Flash_PT(Vfluid, P, T, PP)
                    L1 = result(0) * (1 - S0)
                    V = result(1) * (1 - S0)
                    Vx1 = result(2)
                    Vy = result(3)
                    Dim Sl As Double = result(7) * (1 - S0)
                    If Sl > 0.0 Then
                        Vs = Vs0.MultiplyConstY(S0).AddY(DirectCast(result(8), Double()).MultiplyConstY(Sl)).NormalizeY()
                        S = S0 + Sl
                    End If
                ElseIf PP.RET_VTF.SumY > 0.0 Then

                    result = nl3.Flash_SL(Vx1, P, T, PP)

                    IObj?.SetCurrent

                    'Return New Object() {L, 1 - L, 0.0#, Vx, Vs, L - L_old, ecount, d2 - d1}

                    If S = 0.0 Then
                        S = result(1) * L1
                        Vs = result(4)
                    ElseIf result(1) > 0.0 Then
                        'compounds that crystallize from the liquid join the forced solids
                        Dim Sl As Double = result(1) * L1
                        Vs = Vs.MultiplyConstY(S).AddY(DirectCast(result(4), Double()).MultiplyConstY(Sl)).NormalizeY()
                        S += Sl
                    End If
                    L1 = result(0) * L1

                    Vx1 = result(3)

                End If

                If L2 > 0.0 Then

                    If PP.RET_VTF.SumY > 0.0 OrElse PP.EffectiveForcedSolids(Vz).Count > 0 Then

                        result = nl3.Flash_SL(Vx2, P, T, PP)

                        IObj?.SetCurrent

                        'Return New Object() {L, 1 - L, 0.0#, Vx, Vs, L - L_old, ecount, d2 - d1}

                        Vx2 = result(3)
                        If result(1) > 0.0 Then Vs = Vs.MultiplyConstY(S).AddY(DirectCast(result(4), Double()).MultiplyConstY(result(1) * L2)).NormalizeY()

                        S = S + result(1) * L2
                        L2 = result(0) * L2

                    End If

                End If

            ElseIf S = 0.0 Then

                IObj?.SetCurrent

                'Return New Object() {L, V, Vx, Vy, ecount, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector}

                result = nl3.Flash_PT(Vz, P, T, PP)

                IObj?.SetCurrent

                L1 = result(0)
                V = result(1)
                Vx1 = result(2)
                Vy = result(3)
                Vs = result(8)
                S = result(7)

            End If

            d2 = Date.Now

            dt = d2 - d1

            IObj?.Paragraphs.Add("PT Flash [NL-SVLLE]: Converged successfully. Time taken: " & dt.TotalMilliseconds & " ms")

            IObj?.Close()

            Dim Ki1(n), Ki2(n) As Double

            Ki1 = PP.DW_CalcKvalue(Vx1, Vy, T, P)
            If L2 > 0.0 Then Ki2 = PP.DW_CalcKvalue(Vx2, Vy, T, P)

            If PP.ImmiscibleLiquids.Count > 0 Then

                Dim immscheck As Object() = ProcessImmiscibleLiquids(PP, L1, L2, Vx1, Vx2)

                L1 = DirectCast(immscheck(0), Double)
                Vx1 = DirectCast(immscheck(1), Double())
                L2 = DirectCast(immscheck(2), Double)
                Vx2 = DirectCast(immscheck(3), Double())

            End If

            Return New Object() {L1, V, Vx1, Vy, 0, L2, Vx2, S, Vs, Ki1, Ki2}

        End Function

        Public Overrides Function Flash_PH(ByVal Vz As Double(), ByVal P As Double, ByVal H As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim nl = New NestedLoops
            nl.FlashSettings = FlashSettings
            nl.PTFlashFunction = AddressOf Flash_PT

            Return nl.Flash_PH(Vz, P, H, Tref, PP, ReuseKI, PrevKi)

        End Function

        Public Overrides Function Flash_PS(ByVal Vz As Double(), ByVal P As Double, ByVal S As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim nl = New NestedLoops
            nl.FlashSettings = FlashSettings
            nl.PTFlashFunction = AddressOf Flash_PT

            Return nl.Flash_PS(Vz, P, S, Tref, PP, ReuseKI, PrevKi)

        End Function

        Public Overrides Function Flash_PV(Vz() As Double, P As Double, V As Double, Tref As Double, PP As PropertyPackage, Optional ReuseKI As Boolean = False, Optional PrevKi() As Double = Nothing) As Object

            If PP.EffectiveForcedSolids(Vz).Count > 0 Then

                'we have forced solids

                PP.Flowsheet?.ShowMessage(L10n.T("Warning: when compounds are marked as forced solids, partial or full vaporization calculations are done solids-free. Specified and calculated vapor fractions won't match."), Interfaces.IFlowsheet.MessageType.Warning)

                Dim names = PP.RET_VNAMES
                Dim Vs = PP.RET_NullVector
                Dim Vzns As Double() = Vz.Clone
                Dim S As Double = 0.0
                For Each item In PP.EffectiveForcedSolids(Vz)
                    Dim index = names.ToList.IndexOf(item)
                    Vs(index) = Vz(index)
                    Vzns(index) = 0.0
                Next
                S = Vs.Sum
                Vs = Vs.NormalizeY
                Vzns = Vzns.NormalizeY

                'Return New Object() {L, V, Vx, Vy, T, ecount, Ki, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector}

                Dim result = nl2.Flash_PV(Vzns, P, V, Tref, PP, ReuseKI, PrevKi)

                Dim T, L1, L2, Vx(), Vx2(), Vy() As Double

                L1 = result(0)
                Vx = result(2)
                Vy = result(3)
                T = result(4)
                L2 = result(7)
                Vx2 = result(8)

                Return New Object() {L1 * (1 - S), V * (1 - S), Vx, Vy, T, result(5), result(6), L2 * (1 - S), Vx2, S, Vs}

            Else

                Return nl2.Flash_PV(Vz, P, V, Tref, PP, ReuseKI, PrevKi)

            End If

        End Function

        Public Overrides Function Flash_TV(Vz() As Double, T As Double, V As Double, Pref As Double, PP As PropertyPackage, Optional ReuseKI As Boolean = False, Optional PrevKi() As Double = Nothing) As Object
            Return nl2.Flash_TV(Vz, T, V, Pref, PP, ReuseKI, PrevKi)
        End Function

    End Class

End Namespace


