'    Boston-Britt Inside-Out Flash Algorithms
'    Copyright 2010-2026 Daniel Wagner O. de Medeiros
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

Imports DWSIM.MathOps.MathEx
Imports DWSIM.MathOps.MathEx.Common

Imports System.Threading.Tasks
Imports System.Linq
Imports DWSIM.SharedClasses
Imports DWSIM.Localization

Namespace PropertyPackages.Auxiliary.FlashAlgorithms

    <System.Serializable()> Public Class BostonBrittInsideOut

        Inherits FlashAlgorithm

        Dim n, ecount As Integer
        Dim etol As Double = 0.000001
        Dim itol As Double = 0.000001
        Dim maxit_i As Integer = 100
        Dim maxit_e As Integer = 100
        Dim Vn(n) As String
        Dim Vx(n), Vy(n), Vp(n), ui(n), uic(n), pi(n), Ki(n), fi(n), Vt(n), Vpc(n), VTc(n), Vw(n) As Double
        Dim L, Lf, V, Vf, R, Rant, Tant, Pant, T, T_, Tf, P, P_, Pf, T0, P0, A, B, C, D, E, F, Ac, Bc, Cc, Dc, Ec, Fc As Double
        Dim Kb, Kb0, Kb_ As Double
        Dim DHv, DHl, DHv1, DHv2, DHl1, DHl2, Hv0, Hvid, Hlid, Hf, DHlsp, DHvsp As Double
        Dim DSv, DSl, DSv1, DSv2, DSl1, DSl2, Sv0, Svid, Slid, Sf, DSlsp, DSvsp As Double
        Dim Pb, Pd, Pmin, Pmax, Px, soma_x, soma_y, Tmin, Tmax As Double
        Dim proppack As PropertyPackages.PropertyPackage
        Dim tmpdx, refx, currx As Object
        Dim fastmode As Boolean
        Sub New()
            MyBase.New()
            Order = 7
        End Sub

        Public Overrides ReadOnly Property AlgoType As Interfaces.Enums.FlashMethod
            Get
                Return Interfaces.Enums.FlashMethod.Inside_Out_VLE
            End Get
        End Property

        Public Overrides ReadOnly Property Description As String
            Get
                If GlobalSettings.Settings.CurrentCulture = "pt-BR" Then
                    Return "Algoritmo Flash baseado no procedimento Inside-Out de Boston e Britt. Ref: http://www.sciencedirect.com/science/article/pii/0098135478800155"
                Else
                    Return "Based on the Inside-Out procedure by Boston and Britt. Ref: http://www.sciencedirect.com/science/article/pii/0098135478800155"
                End If
            End Get
        End Property

        Public Overrides ReadOnly Property Name As String
            Get
                Return "Inside-Out VLE (Boston-Britt)"
            End Get
        End Property

        Public Overrides Function Flash_PT(ByVal Vz As Double(), ByVal P As Double, ByVal T As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim r = Flash_PT_IO(Vz, P, T, PP, ReuseKI, PrevKi)

            ' The inside-out loop calls the feed single-phase when the vapour fraction sits at 0 or 1 after ten
            ' outer iterations. An iteration that drifts there from a real two-phase split (NRTL methanol/acetone
            ' near its azeotrope) is confirmed against the nested-loops flash, the default algorithm.
            Dim vr = Convert.ToDouble(r(1)), itr = Convert.ToInt32(r(4))
            If itr > 10 AndAlso (vr >= 0.999999 OrElse vr <= 0.0000001) Then
                Try
                    Dim nl As New NestedLoops() With {.FlashSettings = Me.FlashSettings}
                    Dim rn = nl.Flash_PT(Vz, P, T, PP, ReuseKI, PrevKi)
                    Dim vn = Convert.ToDouble(rn(1))
                    If vn > 0.0000001 AndAlso vn < 0.999999 Then Return rn
                Catch ex As Exception
                End Try
            End If

            Return r

        End Function

        Private Function Flash_PT_IO(ByVal Vz As Double(), ByVal P As Double, ByVal T As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim d1, d2 As Date, dt As TimeSpan
            Dim i, j As Integer

            d1 = Date.Now

            etol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_External_Loop_Tolerance).ToDoubleFromInvariant
            maxit_e = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_External_Iterations)
            itol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Internal_Loop_Tolerance).ToDoubleFromInvariant
            maxit_i = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_Internal_Iterations)
            fastmode = Me.FlashSettings(Interfaces.Enums.FlashSetting.IO_FastMode)

            n = Vz.Length - 1

            proppack = PP

            ReDim Vn(n), Vx(n), Vy(n), Vp(n), ui(n), uic(n), pi(n), Ki(n), fi(n)

            Vn = PP.RET_VNAMES()
            fi = Vz.Clone

            Dim VPc(n), VTc(n), Vw(n), g As Double

            VPc = PP.RET_VPC()
            VTc = PP.RET_VTC()
            Vw = PP.RET_VW()

            '----------------------------------------
            ' STEP 1.1 - Estimate K, Vx, Vy, V and L 
            '----------------------------------------

            'Calculate Ki`s

            If Not ReuseKI Then
                i = 0
                Do
                    'Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                    Vp(i) = VPc(i) * Exp(5.37 * (1 + Vw(i)) * (1 - VTc(i) / T))
                    Ki(i) = Vp(i) / P
                    i += 1
                Loop Until i = n + 1
            Else
                For i = 0 To n
                    Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                    Ki(i) = PrevKi(i)
                Next
            End If

            'Estimate V

            If T > MathEx.Common.Max(proppack.RET_VTC, Vz) Then
                Vy = Vz
                V = 1
                L = 0
                GoTo out
            End If

            i = 0
            Px = 0
            Do
                If Vp(i) <> 0.0# Then Px = Px + (Vz(i) / Vp(i))
                i = i + 1
            Loop Until i = n + 1
            Px = 1 / Px
            Pmin = Px
            i = 0
            Px = 0
            Do
                Px = Px + Vz(i) * Vp(i)
                i = i + 1
            Loop Until i = n + 1

            Pmax = Px
            Pb = Pmax
            Pd = Pmin

            If Abs(Pb - Pd) / Pb < 0.0000001 Then
                'one comp only
                Px = PP.AUX_PVAPM(T)
                If Px <= P Then
                    L = 1
                    V = 0
                    Vx = Vz
                    GoTo out
                Else
                    L = 0
                    V = 1
                    Vy = Vz
                    GoTo out
                End If
            End If

            Dim Vmin, Vmax As Double
            Vmin = 1.0#
            Vmax = 0.0#
            For i = 0 To n
                If (Ki(i) * Vz(i) - 1) / (Ki(i) - 1) < Vmin Then Vmin = (Ki(i) * Vz(i) - 1) / (Ki(i) - 1)
                If (1 - Vz(i)) / (1 - Ki(i)) > Vmax Then Vmax = (1 - Vz(i)) / (1 - Ki(i))
            Next

            If Vmin < 0.0# Then Vmin = 0.0#
            If Vmin = 1.0# Then Vmin = 0.0#
            If Vmax = 0.0# Then Vmax = 1.0#
            If Vmax > 1.0# Then Vmax = 1.0#

            V = (Vmin + Vmax) / 2

            g = 0.0#
            For i = 0 To n
                g += Vz(i) * (Ki(i) - 1) / (V + (1 - V) * Ki(i))
            Next

            If g > 0 Then Vmin = V Else Vmax = V

            V = Vmin + (Vmax - Vmin) / 4

            L = 1 - V

            If n = 0 Then
                If Vp(0) <= P Then
                    L = 1
                    V = 0
                    Vx = Vz
                    GoTo out
                Else
                    L = 0
                    V = 1
                    Vy = Vz
                    GoTo out
                End If
            End If

            i = 0
            Do
                If Vz(i) <> 0 Then
                    Vy(i) = Vz(i) * Ki(i) / ((Ki(i) - 1) * V + 1)
                    Vx(i) = Vy(i) / Ki(i)
                Else
                    Vy(i) = 0
                    Vx(i) = 0
                End If
                i += 1
            Loop Until i = n + 1

            i = 0
            soma_x = 0
            soma_y = 0
            Do
                soma_x = soma_x + Vx(i)
                soma_y = soma_y + Vy(i)
                i = i + 1
            Loop Until i = n + 1
            i = 0
            Do
                Vx(i) = Vx(i) / soma_x
                Vy(i) = Vy(i) / soma_y
                i = i + 1
            Loop Until i = n + 1

            Kb = 1 'CalcKbj1(Ki)
            Kb0 = 1 'Kb

            For i = 0 To n
                If Ki(i) > 0 Then ui(i) = Log(Ki(i)) Else ui(i) = -50.0
            Next

            Dim fx(n), x(n), dfdx(n, n), dx(n), xbr(n), fbr(n) As Double
            Dim bo As New BrentOpt.Brent
            Dim bo2 As New BrentOpt.BrentMinimize

            ecount = 0

            R = Kb * V / (Kb * V + Kb0 * L)

            Do

                '--------------------------------------------------------------
                ' STEPS 2, 3, 4, 5, 6, 7 and 8 - Calculate R and Energy Balance
                '--------------------------------------------------------------

                Dim fr As Double
                bo2.DefineFuncDelegate(AddressOf TPErrorFunc)
                Rant = R
                fr = bo2.brentoptimize(0.0#, 1.0#, 1.0E-20, R)

                Me.TPErrorFunc(R)

                If V < 0.0000001 And ecount > 10 Then
                    R = 0
                    L = 1.0#
                    V = 0.0#
                    For i = 0 To n
                        Dim denom_pi = 1 - R + Kb0 * R * Exp(ui(i))
                        If Math.Abs(denom_pi) < 1.0E-30 Then denom_pi = 1.0E-30
                        pi(i) = fi(i) / denom_pi
                    Next
                    Dim sumpi As Double = 0
                    Dim sumeuipi As Double = 0
                    For i = 0 To n
                        sumpi += pi(i)
                        sumeuipi += Exp(ui(i)) * pi(i)
                    Next
                    For i = 0 To n
                        Vx(i) = pi(i) / sumpi
                        Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
                    Next
                    Exit Do
                ElseIf V > 0.999999 And ecount > 10 Then
                    R = 1
                    L = 0.0#
                    V = 1.0#
                    For i = 0 To n
                        Dim denom_pi = 1 - R + Kb0 * R * Exp(ui(i))
                        If Math.Abs(denom_pi) < 1.0E-30 Then denom_pi = 1.0E-30
                        pi(i) = fi(i) / denom_pi
                    Next
                    Dim sumpi As Double = 0
                    Dim sumeuipi As Double = 0
                    For i = 0 To n
                        sumpi += pi(i)
                        sumeuipi += Exp(ui(i)) * pi(i)
                    Next
                    For i = 0 To n
                        Vx(i) = pi(i) / sumpi
                        Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
                    Next
                    Exit Do
                End If

                'At this point, we have converged R for the simplified model. Proceed to step 9.

                '----------------------------------------------------------
                ' STEP 9 - Rigorous model Enthalpy and K-values calculation
                '----------------------------------------------------------

                Ki = PP.DW_CalcKvalue(Vx, Vy, T, P)
                'Kb = CalcKbj1(Ki)

                For i = 0 To n
                    'a compound at z = 0 keeps its variable: it adds nothing to the error or to the update
                    If fi(i) = 0.0 Then uic(i) = ui(i) Else uic(i) = Log(Ki(i))
                Next

                '-------------------------------------------
                ' STEP 10 - Update variables using Broyden, or not
                '-------------------------------------------

                For i = 0 To n
                    fx(i) = (ui(i) - uic(i))
                    x(i) = ui(i)
                Next

                If fastmode = 1 Then

                    If ecount = 0 Then
                        For i = 0 To n
                            For j = 0 To n
                                If i = j Then dfdx(i, j) = 1 Else dfdx(i, j) = 0
                            Next
                        Next
                        Broyden.broydn(n, x, fx, dx, xbr, fbr, dfdx, 0)
                    Else
                        Broyden.broydn(n, x, fx, dx, xbr, fbr, dfdx, 1)
                    End If

                    For i = 0 To n
                        ui(i) = ui(i) + dx(i)
                    Next

                Else

                    For i = 0 To n
                        ui(i) = uic(i)
                    Next

                End If

                ecount += 1

                If Double.IsNaN(V) Then Throw New Exception(Calculator.GetLocalString("PropPack_FlashTPVapFracError"))
                If ecount > maxit_e Then Throw New Exception(Calculator.GetLocalString("PropPack_FlashMaxIt2"))

                WriteDebugInfo("PT Flash [IO]: Iteration #" & ecount & ", VF = " & V)

                If Not proppack.CurrentMaterialStream.Flowsheet Is Nothing Then proppack.CurrentMaterialStream.Flowsheet.CheckStatus()

            Loop Until AbsSum(fx) < etol

            d2 = Date.Now

            dt = d2 - d1

            WriteDebugInfo("PT Flash [IO]: Converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms. Error function value: " & AbsSum(fx))

out:
            If PP.ImmiscibleLiquids.Count > 0 Then

                Dim immscheck As Object() = ProcessImmiscibleLiquids(PP, L, 0.0, Vx, PP.RET_NullVector())

                Dim L1 = DirectCast(immscheck(0), Double)
                Dim Vx1 = DirectCast(immscheck(1), Double())
                Dim L2 = DirectCast(immscheck(2), Double)
                Dim Vx2 = DirectCast(immscheck(3), Double())

                Return New Object() {L1, V, Vx1, Vy, ecount, L2, Vx2, 0.0#, PP.RET_NullVector(), Ki}

            Else

                Return New Object() {L, V, Vx, Vy, ecount, 0.0#, PP.RET_NullVector(), 0.0#, PP.RET_NullVector(), Ki}

            End If

        End Function

        Public Overrides Function Flash_PH(ByVal Vz As Double(), ByVal P As Double, ByVal H As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            If PP.EnthalpyEntropyCpCvCalculationMode = PropertyPackage.EnthalpyEntropyCpCvCalcMode.Ideal Then
                Throw New Exception(L10n.T("Inside-Out PH Flash doesn't work with 'Ideal' Enthalpy/Cp calculation mode enabled. Please change it to 'Lee-Kesler' or 'Excess', or use another Flash Algorithm."))
            End If

            Dim d1, d2 As Date, dt As TimeSpan
            Dim i, j As Integer

            d1 = Date.Now

            maxit_i = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Maximum_Number_Of_Internal_Iterations)
            maxit_e = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Maximum_Number_Of_External_Iterations)
            itol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Internal_Loop_Tolerance).ToDoubleFromInvariant
            etol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_External_Loop_Tolerance).ToDoubleFromInvariant

            n = Vz.Length - 1

            proppack = PP
            Hf = H * PP.AUX_MMM(Vz)
            Pf = P

            ReDim Vn(n), Vx(n), Vy(n), Vp(n), ui(n), uic(n), pi(n), Ki(n), fi(n), Vpc(n), VTc(n), Vw(n)

            Vn = PP.RET_VNAMES()
            VTc = PP.RET_VTC
            fi = Vz.Clone

            Tmin = 0
            Tmax = 0
            If Tref = 0.0# Or Double.IsNaN(Tref) Then
                i = 0
                Tref = 0
                Do
                    Tref += 0.8 * Vz(i) * VTc(i)
                    Tmin += 0.1 * Vz(i) * VTc(i)
                    Tmax += 5.0 * Vz(i) * VTc(i)
                    i += 1
                Loop Until i = n + 1
            Else
                Tmin = Tref - 200
                Tmax = Tref + 200
            End If
            If Tmin < 100 Then Tmin = 100

            '--------------------------------------
            ' STEP 1 - Assume u, A, B, C, D, E, F 
            '--------------------------------------

            T = Tref + 1
            T_ = Tref - 1
            T0 = Tref

            '----------------------------------------
            ' STEP 1.1 - Estimate K, Vx, Vy, V and L 
            '----------------------------------------

            'Calculate Ki`s

            Vpc = PP.RET_VPC
            VTc = PP.RET_VTC
            Vw = PP.RET_VW

            If Not ReuseKI Then
                i = 0
                Do
                    Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                    Ki(i) = Vpc(i) / P * Math.Exp(5.373 * (1 + Vw(i)) * (1 - VTc(i) / T))
                    i += 1
                Loop Until i = n + 1
            Else
                For i = 0 To n
                    Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                    Ki(i) = PrevKi(i)
                Next
            End If

            'Estimate V

            i = 0
            Px = 0
            Do
                If Vp(i) <> 0.0# Then Px = Px + (Vz(i) / Vp(i))
                i = i + 1
            Loop Until i = n + 1
            Px = 1 / Px
            Pmin = Px
            i = 0
            Px = 0
            Do
                Px = Px + Vz(i) * Vp(i)
                i = i + 1
            Loop Until i = n + 1

            Pmax = Px
            Pb = Pmax
            Pd = Pmin

            If P <= Pd Then
                'vapor only
                L = 0
                V = 1
            ElseIf P >= Pb Then
                'liquid only
                L = 1
                V = 0
            Else
                'VLE
                V = 1 - (P - Pd) / (Pb - Pd)
                L = 1 - V
            End If

            If n = 0 Then
                If Vp(0) <= P Then
                    L = 1
                    V = 0
                Else
                    L = 0
                    V = 1
                End If
            End If

            If T > MathEx.Common.Max(VTc, Vz) Then
                V = 1
                L = 0
            End If

            i = 0
            Do
                If Vz(i) <> 0 Then
                    Vy(i) = Vz(i) * Ki(i) / ((Ki(i) - 1) * V + 1)
                    Vx(i) = Vy(i) / Ki(i)
                Else
                    Vy(i) = 0
                    Vx(i) = 0
                End If
                i += 1
            Loop Until i = n + 1

            i = 0
            soma_x = 0
            soma_y = 0
            Do
                soma_x = soma_x + Vx(i)
                soma_y = soma_y + Vy(i)
                i = i + 1
            Loop Until i = n + 1
            i = 0
            Do
                Vx(i) = Vx(i) / soma_x
                Vy(i) = Vy(i) / soma_y
                i = i + 1
            Loop Until i = n + 1

            Dim K_ As Double() = PP.DW_CalcKvalue(Vx, Vy, T_, P)
            Dim Kt As Double() = PP.DW_CalcKvalue(Vx, Vy, T, P)
            'both ends of the finite difference from the same compound
            Dim jb As Integer = CalcKbj1Index(Kt)
            Kb_ = RefK(K_(jb))
            Kb = RefK(Kt(jb))
            Kb0 = Kb_

            Dim invTdiff_AB As Double = 1 / T_ - 1 / T
            If Math.Abs(invTdiff_AB) < 1.0E-30 Then invTdiff_AB = Math.Sign(invTdiff_AB + 1.0E-30) * 1.0E-30
            If Kb_ > 0 AndAlso Kb > 0 Then
                B = Log(Kb_ / Kb) / invTdiff_AB
            Else
                B = 0.0
            End If
            If Kb > 0 Then
                A = Log(Kb) - B * (1 / T - 1 / T_)
            Else
                A = 0.0
            End If

            For i = 0 To n
                If Ki(i) > 0 AndAlso Kb > 0 Then
                    ui(i) = Log(Ki(i) / Kb)
                Else
                    ui(i) = 0.0
                End If
            Next

            If Settings.EnableParallelProcessing Then

                Dim task1 = TaskHelper.Run(Sub()
                                               DHv1 = PP.DW_CalcEnthalpyDeparture(Vy, T, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy) / 1000
                                               DHv2 = PP.DW_CalcEnthalpyDeparture(Vy, Tref, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy) / 1000
                                               C = DHv2
                                               Dim dT_v = T - Tref : If Math.Abs(dT_v) < 0.0000000001 Then dT_v = 0.0000000001
                                               D = (DHv1 - C) / dT_v
                                           End Sub,
                                                      Settings.TaskCancellationTokenSource.Token)
                Dim task2 = TaskHelper.Run(Sub()
                                               If T < MathEx.Common.Max(VTc, Vz) Then
                                                   DHl1 = PP.DW_CalcEnthalpyDeparture(Vx, T, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx) / 1000
                                                   DHl2 = PP.DW_CalcEnthalpyDeparture(Vx, Tref, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx) / 1000
                                                   E = DHl2
                                                   Dim dT_l = T - Tref : If Math.Abs(dT_l) < 0.0000000001 Then dT_l = 0.0000000001
                                                   F = (DHl1 - E) / dT_l
                                               Else
                                                   E = 0
                                                   F = 0
                                               End If
                                           End Sub,
                                                  Settings.TaskCancellationTokenSource.Token)
                Task.WaitAll(task1, task2)

            Else
                DHv1 = PP.DW_CalcEnthalpyDeparture(Vy, T, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy) / 1000
                DHv2 = PP.DW_CalcEnthalpyDeparture(Vy, Tref, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy) / 1000
                C = DHv2
                Dim dT_v2 = T - Tref : If Math.Abs(dT_v2) < 0.0000000001 Then dT_v2 = 0.0000000001
                D = (DHv1 - C) / dT_v2
                If T < MathEx.Common.Max(VTc, Vz) Then
                    DHl1 = PP.DW_CalcEnthalpyDeparture(Vx, T, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx) / 1000
                    DHl2 = PP.DW_CalcEnthalpyDeparture(Vx, Tref, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx) / 1000
                    E = DHl2
                    Dim dT_l2 = T - Tref : If Math.Abs(dT_l2) < 0.0000000001 Then dT_l2 = 0.0000000001
                    F = (DHl1 - E) / dT_l2
                Else
                    E = 0
                    F = 0
                End If
            End If

            Dim fx(n + 6), x(n + 6), dfdx(n + 6, n + 6), dx(n + 6), xbr(n + 6), fbr(n + 6) As Double
            Dim bo As New BrentOpt.Brent
            Dim bo2 As New BrentOpt.BrentMinimize

            Dim fr As Double

            ecount = 0
            R = Kb * V / (Kb * V + Kb0 * L)

restart:    Do

                '--------------------------------------------------------------
                ' STEPS 2, 3, 4, 5, 6, 7 and 8 - Calculate R and Energy Balance
                '--------------------------------------------------------------

                Rant = R

                bo2.DefineFuncDelegate(AddressOf EnergyBalanceAbs)
                fr = bo2.brentoptimize(0.0#, 1.0#, 1.0E-20, R)

                Me.EnergyBalance(R)

                If V < 0.0000001 Then
                    R = 0
                    L = 1.0#
                    V = 0.0#
                    For i = 0 To n
                        Dim denom_pi = 1 - R + Kb0 * R * Exp(ui(i))
                        If Math.Abs(denom_pi) < 1.0E-30 Then denom_pi = 1.0E-30
                        pi(i) = fi(i) / denom_pi
                    Next
                    Dim sumpi As Double = 0
                    Dim sumeuipi As Double = 0
                    For i = 0 To n
                        sumpi += pi(i)
                        sumeuipi += Exp(ui(i)) * pi(i)
                    Next
                    For i = 0 To n
                        Vx(i) = pi(i) / sumpi
                        Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
                    Next
                ElseIf V > 0.999999 Then
                    R = 1
                    L = 0.0#
                    V = 1.0#
                    For i = 0 To n
                        Dim denom_pi = 1 - R + Kb0 * R * Exp(ui(i))
                        If Math.Abs(denom_pi) < 1.0E-30 Then denom_pi = 1.0E-30
                        pi(i) = fi(i) / denom_pi
                    Next
                    Dim sumpi As Double = 0
                    Dim sumeuipi As Double = 0
                    For i = 0 To n
                        sumpi += pi(i)
                        sumeuipi += Exp(ui(i)) * pi(i)
                    Next
                    For i = 0 To n
                        Vx(i) = pi(i) / sumpi
                        Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
                    Next
                End If

                'At this point, we have converged T and R for the simplified model. Proceed to step 9.

                '----------------------------------------------------------
                ' STEP 9 - Rigorous model Enthalpy and K-values calculation
                '----------------------------------------------------------

                Ki = PP.DW_CalcKvalue(Vx, Vy, T, P)

                For i = 0 To n
                    'a compound at z = 0 keeps its variable: it adds nothing to the error or to the update
                    If fi(i) <> 0.0 AndAlso Ki(i) > 0 AndAlso Kb > 0 Then
                        uic(i) = Log(Ki(i) / Kb)
                    Else
                        uic(i) = ui(i)
                    End If
                Next

                Dim invTdiff_c As Double = 1 / T_ - 1 / T
                If Math.Abs(invTdiff_c) < 1.0E-30 Then invTdiff_c = Math.Sign(invTdiff_c + 1.0E-30) * 1.0E-30
                If Kb_ > 0 AndAlso Kb > 0 Then
                    Bc = Log(Kb_ / Kb) / invTdiff_c
                Else
                    Bc = B
                End If
                If Kb > 0 Then
                    Ac = Log(Kb) - Bc * (1 / T - 1 / T_)
                Else
                    Ac = A
                End If

                If Settings.EnableParallelProcessing Then

                    Dim task1 = TaskHelper.Run(Sub()
                                                   DHv1 = PP.DW_CalcEnthalpyDeparture(Vy, T, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy) / 1000
                                                   DHv2 = PP.DW_CalcEnthalpyDeparture(Vy, T0, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy) / 1000
                                                   Cc = DHv2
                                                   Dim dT_vc = T - T0 : If Math.Abs(dT_vc) < 0.0000000001 Then dT_vc = 0.0000000001
                                                   Dc = (DHv1 - Cc) / dT_vc
                                               End Sub,
                                                      Settings.TaskCancellationTokenSource.Token)
                    Dim task2 = TaskHelper.Run(Sub()
                                                   If T < MathEx.Common.Max(VTc, Vz) Then
                                                       DHl1 = PP.DW_CalcEnthalpyDeparture(Vx, T, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx) / 1000
                                                       DHl2 = PP.DW_CalcEnthalpyDeparture(Vx, T0, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx) / 1000
                                                       Ec = DHl2
                                                       Dim dT_lc = T - T0 : If Math.Abs(dT_lc) < 0.0000000001 Then dT_lc = 0.0000000001
                                                       Fc = (DHl1 - Ec) / dT_lc
                                                   Else
                                                       Ec = 0
                                                       Fc = 0
                                                   End If
                                               End Sub,
                                                  Settings.TaskCancellationTokenSource.Token)
                    Task.WaitAll(task1, task2)

                Else
                    DHv1 = PP.DW_CalcEnthalpyDeparture(Vy, T, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy) / 1000
                    DHv2 = PP.DW_CalcEnthalpyDeparture(Vy, T0, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy) / 1000
                    Cc = DHv2
                    Dim dT_vc2 = T - T0 : If Math.Abs(dT_vc2) < 0.0000000001 Then dT_vc2 = 0.0000000001
                    Dc = (DHv1 - Cc) / dT_vc2
                    If T < MathEx.Common.Max(VTc, Vz) Then
                        DHl1 = PP.DW_CalcEnthalpyDeparture(Vx, T, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx) / 1000
                        DHl2 = PP.DW_CalcEnthalpyDeparture(Vx, T0, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx) / 1000
                        Ec = DHl2
                        Dim dT_lc2 = T - T0 : If Math.Abs(dT_lc2) < 0.0000000001 Then dT_lc2 = 0.0000000001
                        Fc = (DHl1 - Ec) / dT_lc2
                    Else
                        Ec = 0
                        Fc = 0
                    End If
                End If

                '-------------------------------------------
                ' STEP 10 - Update variables using Broyden, or not
                '-------------------------------------------

                For i = 0 To n
                    fx(i) = (ui(i) - uic(i))
                    x(i) = ui(i)
                Next

                fx(n + 1) = (A - Ac)
                fx(n + 2) = (B - Bc)
                fx(n + 3) = (C - Cc)
                fx(n + 4) = (D - Dc)
                fx(n + 5) = (E - Ec)
                fx(n + 6) = (F - Fc)

                x(n + 1) = A
                x(n + 2) = B
                x(n + 3) = C
                x(n + 4) = D
                x(n + 5) = E
                x(n + 6) = F

                If Me.FlashSettings(Interfaces.Enums.FlashSetting.IO_FastMode) = False Then

                    For i = 0 To n
                        ui(i) = uic(i)
                    Next

                    A = Ac
                    B = Bc
                    C = Cc
                    D = Dc
                    E = Ec
                    F = Fc

                Else

                    If ecount = 0 Then
                        For i = 0 To n + 6
                            For j = 0 To n + 6
                                If i = j Then dfdx(i, j) = 1 Else dfdx(i, j) = 0
                            Next
                        Next
                        Broyden.broydn(n + 6, x, fx, dx, xbr, fbr, dfdx, 0)
                    Else
                        Broyden.broydn(n + 6, x, fx, dx, xbr, fbr, dfdx, 1)
                    End If

                    For i = 0 To n
                        ui(i) = ui(i) + dx(i)
                    Next

                    A += dx(n + 1)
                    B += dx(n + 2)
                    C += dx(n + 3)
                    D += dx(n + 4)
                    E += dx(n + 5)
                    F += dx(n + 6)

                End If

                ecount += 1

                If Double.IsNaN(AbsSum(fx)) Then Throw New Exception(Calculator.GetLocalString("PropPack_FlashError"))

                WriteDebugInfo("PH Flash [IO]: Iteration #" & ecount & ", T = " & T)
                WriteDebugInfo("PH Flash [IO]: Iteration #" & ecount & ", VF = " & V)
                WriteDebugInfo("PH Flash [IO]: Iteration #" & ecount & ", H error = " & fr)

                If Not proppack.CurrentMaterialStream.Flowsheet Is Nothing Then proppack.CurrentMaterialStream.Flowsheet.CheckStatus()

            Loop Until AbsSum(fx) < etol Or ecount > maxit_e

            If Abs(fr) > itol Then

                Dim Tl, Tv, Te As Double

                Te = PP.AUX_TCM(Phase.Mixture) * 0.8

                'single phase solution found (liquid only). Obtain T using single phase calculation.
                Dim x1, fx2, dfdx2 As Double

                Dim eps_sp As Double = 1.0

                ecount = 0
                If Tref = 0 Then Tref = 298.15
                x1 = Tref
                Do
                    fx2 = EnergyBalanceSPL(x1, Nothing)
                    If Math.Abs(fx2) < etol Then Exit Do
                    dfdx2 = (EnergyBalanceSPL(x1 + eps_sp, Nothing) - fx2) / eps_sp
                    If Math.Abs(dfdx2) < 1.0E-20 Then dfdx2 = -Math.Sign(fx2) * 1.0E-20
                    Dim dx_sp = fx2 / dfdx2
                    If Math.Abs(dx_sp) > 50.0 Then dx_sp = 50.0 * Math.Sign(dx_sp)
                    x1 = x1 - dx_sp
                    If x1 < 10.0 Then x1 = 10.0
                    ecount += 1
                Loop Until ecount > maxit_e Or Double.IsNaN(x1)
                Tl = x1
                Vx = Vz

                'single phase solution found (vapor only). Obtain T using single phase calculation.
                ecount = 0
                If Tref = 0 Then Tref = 298.15
                x1 = Tref
                Do
                    fx2 = EnergyBalanceSPV(x1, Nothing)
                    If Math.Abs(fx2) < etol Then Exit Do
                    dfdx2 = (EnergyBalanceSPV(x1 + eps_sp, Nothing) - fx2) / eps_sp
                    If Math.Abs(dfdx2) < 1.0E-20 Then dfdx2 = -Math.Sign(fx2) * 1.0E-20
                    Dim dx_sp2 = fx2 / dfdx2
                    If Math.Abs(dx_sp2) > 50.0 Then dx_sp2 = 50.0 * Math.Sign(dx_sp2)
                    x1 = x1 - dx_sp2
                    If x1 < 10.0 Then x1 = 10.0
                    ecount += 1
                Loop Until ecount > maxit_e Or Double.IsNaN(x1)
                Tv = x1
                Vy = Vz

                ' Select the physically meaningful single-phase solution
                ' Te is 80% of mixture critical T - below Te we expect liquid, above we expect vapor
                If Not Double.IsNaN(Tl) AndAlso Tl > 0 AndAlso Tl < Te Then
                    ' Liquid solution is below critical - valid liquid
                    T = Tl
                    L = 1.0 : V = 0.0
                    Vx = Vz
                ElseIf Not Double.IsNaN(Tv) AndAlso Tv > 0 Then
                    ' Use vapor solution
                    T = Tv
                    L = 0.0 : V = 1.0
                    Vy = Vz
                ElseIf Not Double.IsNaN(Tl) AndAlso Tl > 0 Then
                    T = Tl
                    L = 1.0 : V = 0.0
                    Vx = Vz
                Else
                    ' Both failed - use Tref
                    T = Tref
                End If

                'confirm single-phase solution with a PT Flash.
                Try
                    Dim res As Object = Me.Flash_PT(Vz, P, T, PP, False, Nothing)
                    If Abs(L - CDbl(res(0))) > 0.0001 And Abs(V - CDbl(res(1))) > 0.0001 Then
                        'NOT SP solution. go back to 2-phase loop.
                        GoTo restart
                    End If
                Catch ex As Exception
                    ' PT Flash confirmation failed - keep current solution
                End Try

            Else

                If ecount > maxit_e Then Throw New Exception(Calculator.GetLocalString("PropPack_FlashMaxIt"))

            End If

            d2 = Date.Now

            dt = d2 - d1

            WriteDebugInfo("PH Flash [IO]: Converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms. Error function value: " & AbsSum(fx))

            Return New Object() {L, V, Vx, Vy, T, ecount, Ki, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector}

        End Function

        Public Overrides Function Flash_PS(ByVal Vz As Double(), ByVal P As Double, ByVal S As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim d1, d2 As Date, dt As TimeSpan
            Dim i, j As Integer

            d1 = Date.Now

            maxit_i = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Maximum_Number_Of_Internal_Iterations)
            maxit_e = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Maximum_Number_Of_External_Iterations)
            itol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Internal_Loop_Tolerance).ToDoubleFromInvariant
            etol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_External_Loop_Tolerance).ToDoubleFromInvariant

            n = Vz.Length - 1

            proppack = PP
            Sf = S * PP.AUX_MMM(Vz)
            Pf = P

            ReDim Vn(n), Vx(n), Vy(n), Vp(n), ui(n), uic(n), pi(n), Ki(n), fi(n), Vt(n), Vpc(n), VTc(n), Vw(n)

            Vn = PP.RET_VNAMES()
            VTc = PP.RET_VTC
            fi = Vz.Clone

            Tmin = 0
            Tmax = 0
            If Tref = 0 Or Double.IsNaN(Tref) Then
                i = 0
                Tref = 0
                Do
                    Tref += 0.8 * Vz(i) * VTc(i)
                    Tmin += 0.1 * Vz(i) * VTc(i)
                    Tmax += 5.0 * Vz(i) * VTc(i)
                    i += 1
                Loop Until i = n + 1
            Else
                Tmin = Tref - 200
                Tmax = Tref + 200
            End If
            If Tmin < 100 Then Tmin = 100

            '--------------------------------------
            ' STEP 1 - Assume u, A, B, C, D, E, F 
            '--------------------------------------

            T = Tref - 0.1
            T_ = Tref - 0.2
            T0 = Tref

            '----------------------------------------
            ' STEP 1.1 - Estimate K, Vx, Vy, V and L 
            '----------------------------------------

            'Calculate Ki`s

            Vpc = PP.RET_VPC
            VTc = PP.RET_VTC
            Vw = PP.RET_VW

            If Not ReuseKI Then
                i = 0
                Do
                    Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                    Ki(i) = Vpc(i) / P * Math.Exp(5.373 * (1 + Vw(i)) * (1 - VTc(i) / T))
                    i += 1
                Loop Until i = n + 1
            Else
                For i = 0 To n
                    Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                    Ki(i) = PrevKi(i)
                Next
            End If

            'Estimate V

            i = 0
            Px = 0
            Do
                If Vp(i) <> 0.0# Then Px = Px + (Vz(i) / Vp(i))
                i = i + 1
            Loop Until i = n + 1
            Px = 1 / Px
            Pmin = Px
            i = 0
            Px = 0
            Do
                Px = Px + Vz(i) * Vp(i)
                i = i + 1
            Loop Until i = n + 1

            Pmax = Px
            Pb = Pmax
            Pd = Pmin

            If P <= Pd Then
                'vapor only
                L = 0
                V = 1
            ElseIf P >= Pb Then
                'liquid only
                L = 1
                V = 0
            Else
                'VLE
                V = 1 - (P - Pd) / (Pb - Pd)
                L = 1 - V
            End If

            If n = 0 Then
                If Vp(0) <= P Then
                    L = 1
                    V = 0
                Else
                    L = 0
                    V = 1
                End If
            End If

            If T > MathEx.Common.Max(proppack.RET_VTC, Vz) Then
                V = 1
                L = 0
            End If

            i = 0
            Do
                If Vz(i) <> 0 Then
                    Vy(i) = Vz(i) * Ki(i) / ((Ki(i) - 1) * V + 1)
                    Vx(i) = Vy(i) / Ki(i)
                Else
                    Vy(i) = 0
                    Vx(i) = 0
                End If
                i += 1
            Loop Until i = n + 1

            i = 0
            soma_x = 0
            soma_y = 0
            Do
                soma_x = soma_x + Vx(i)
                soma_y = soma_y + Vy(i)
                i = i + 1
            Loop Until i = n + 1
            i = 0
            Do
                Vx(i) = Vx(i) / soma_x
                Vy(i) = Vy(i) / soma_y
                i = i + 1
            Loop Until i = n + 1

            'Kb at T from the same K values and the same compound as Kb_ at T_: with the Wilson estimate at T
            'against the EOS at T_ (0.1 K apart) the slope B of the Kb model came out of the order of 1E+5 K
            Dim K_ As Double() = PP.DW_CalcKvalue(Vx, Vy, T_, P)
            Dim Kt As Double() = PP.DW_CalcKvalue(Vx, Vy, T, P)
            Dim jb As Integer = CalcKbj1Index(Kt)
            Kb_ = RefK(K_(jb))
            Kb0 = Kb_

            Kb = RefK(Kt(jb))

            Dim invTdiff_AB As Double = 1 / T_ - 1 / T
            If Math.Abs(invTdiff_AB) < 1.0E-30 Then invTdiff_AB = Math.Sign(invTdiff_AB + 1.0E-30) * 1.0E-30
            If Kb_ > 0 AndAlso Kb > 0 Then
                B = Log(Kb_ / Kb) / invTdiff_AB
            Else
                B = 0.0
            End If
            If Kb > 0 Then
                A = Log(Kb) - B * (1 / T - 1 / T_)
            Else
                A = 0.0
            End If

            For i = 0 To n
                If Ki(i) > 0 AndAlso Kb > 0 Then
                    ui(i) = Log(Ki(i) / Kb)
                Else
                    ui(i) = 0.0
                End If
            Next

            If Settings.EnableParallelProcessing Then

                Dim task1 As Task = TaskHelper.Run(Sub()
                                                       DSv1 = PP.DW_CalcEntropyDeparture(Vy, T, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy)
                                                       DSv2 = PP.DW_CalcEntropyDeparture(Vy, Tref, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy)
                                                       C = DSv2
                                                       Dim dT_sv1 = T - Tref : If Math.Abs(dT_sv1) < 0.0000000001 Then dT_sv1 = 0.0000000001
                                                       D = (DSv1 - C) / dT_sv1
                                                   End Sub)
                Dim task2 As Task = TaskHelper.Run(Sub()
                                                       If T < MathEx.Common.Max(VTc, Vz) Then
                                                           DSl1 = PP.DW_CalcEntropyDeparture(Vx, T, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx)
                                                           DSl2 = PP.DW_CalcEntropyDeparture(Vx, Tref, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx)
                                                           E = DSl2
                                                           Dim dT_sl1 = T - Tref : If Math.Abs(dT_sl1) < 0.0000000001 Then dT_sl1 = 0.0000000001
                                                           F = (DSl1 - E) / dT_sl1
                                                       Else
                                                           E = 0
                                                           F = 0
                                                       End If
                                                   End Sub)
                Task.WaitAll(task1, task2)

            Else
                DSv1 = PP.DW_CalcEntropyDeparture(Vy, T, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy)
                DSv2 = PP.DW_CalcEntropyDeparture(Vy, Tref, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy)
                C = DSv2
                Dim dT_sv2 = T - Tref : If Math.Abs(dT_sv2) < 0.0000000001 Then dT_sv2 = 0.0000000001
                D = (DSv1 - C) / dT_sv2
                If T < MathEx.Common.Max(VTc, Vz) Then
                    DSl1 = PP.DW_CalcEntropyDeparture(Vx, T, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx)
                    DSl2 = PP.DW_CalcEntropyDeparture(Vx, Tref, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx)
                    E = DSl2
                    Dim dT_sl2 = T - Tref : If Math.Abs(dT_sl2) < 0.0000000001 Then dT_sl2 = 0.0000000001
                    F = (DSl1 - E) / dT_sl2
                Else
                    E = 0
                    F = 0
                End If
            End If

            Dim fx(n + 6), x(n + 6), dfdx(n + 6, n + 6), dx(n + 6), xbr(n + 6), fbr(n + 6) As Double
            Dim bo As New BrentOpt.Brent
            Dim bo2 As New BrentOpt.BrentMinimize

            Dim fr As Double

            ecount = 0
            R = Kb * V / (Kb * V + Kb0 * L)

restart:    Do

                '--------------------------------------------------------------
                ' STEPS 2, 3, 4, 5, 6, 7 and 8 - Calculate R and Entropy Balance
                '--------------------------------------------------------------

                Rant = R

                bo2.DefineFuncDelegate(AddressOf EntropyBalanceAbs)
                fr = bo2.brentoptimize(0.0#, 1.0#, 1.0E-20, R)

                Me.EntropyBalance(R)

                If V < 0.0000001 Then
                    R = 0
                    L = 1.0#
                    V = 0.0#
                    For i = 0 To n
                        Dim denom_pi = 1 - R + Kb0 * R * Exp(ui(i))
                        If Math.Abs(denom_pi) < 1.0E-30 Then denom_pi = 1.0E-30
                        pi(i) = fi(i) / denom_pi
                    Next
                    Dim sumpi As Double = 0
                    Dim sumeuipi As Double = 0
                    For i = 0 To n
                        sumpi += pi(i)
                        sumeuipi += Exp(ui(i)) * pi(i)
                    Next
                    For i = 0 To n
                        Vx(i) = pi(i) / sumpi
                        Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
                    Next
                ElseIf V > 0.999999 Then
                    R = 1
                    L = 0.0#
                    V = 1.0#
                    For i = 0 To n
                        Dim denom_pi = 1 - R + Kb0 * R * Exp(ui(i))
                        If Math.Abs(denom_pi) < 1.0E-30 Then denom_pi = 1.0E-30
                        pi(i) = fi(i) / denom_pi
                    Next
                    Dim sumpi As Double = 0
                    Dim sumeuipi As Double = 0
                    For i = 0 To n
                        sumpi += pi(i)
                        sumeuipi += Exp(ui(i)) * pi(i)
                    Next
                    For i = 0 To n
                        Vx(i) = pi(i) / sumpi
                        Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
                    Next
                End If

                'At this point, we have converged T and R for the simplified model. Proceed to step 9.

                '----------------------------------------------------------
                ' STEP 9 - Rigorous model Entropy and K-values calculation
                '----------------------------------------------------------

                Ki = PP.DW_CalcKvalue(Vx, Vy, T, P)

                For i = 0 To n
                    'a compound at z = 0 keeps its variable: it adds nothing to the error or to the update
                    If fi(i) <> 0.0 AndAlso Ki(i) > 0 AndAlso Kb > 0 Then
                        uic(i) = Log(Ki(i) / Kb)
                    Else
                        uic(i) = ui(i)
                    End If
                Next

                Dim invTdiff_c As Double = 1 / T_ - 1 / T
                If Math.Abs(invTdiff_c) < 1.0E-30 Then invTdiff_c = Math.Sign(invTdiff_c + 1.0E-30) * 1.0E-30
                If Kb_ > 0 AndAlso Kb > 0 Then
                    Bc = Log(Kb_ / Kb) / invTdiff_c
                Else
                    Bc = B
                End If
                If Kb > 0 Then
                    Ac = Log(Kb) - Bc * (1 / T - 1 / T_)
                Else
                    Ac = A
                End If

                If Settings.EnableParallelProcessing Then

                    Dim task1 As Task = TaskHelper.Run(Sub()
                                                           DSv1 = PP.DW_CalcEntropyDeparture(Vy, T, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy)
                                                           DSv2 = PP.DW_CalcEntropyDeparture(Vy, T0, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy)
                                                           Cc = DSv2
                                                           Dim dT_svc1 = T - T0 : If Math.Abs(dT_svc1) < 0.0000000001 Then dT_svc1 = 0.0000000001
                                                           Dc = (DSv1 - Cc) / dT_svc1
                                                       End Sub)
                    Dim task2 As Task = TaskHelper.Run(Sub()
                                                           If T < MathEx.Common.Max(VTc, Vz) Then
                                                               DSl1 = PP.DW_CalcEntropyDeparture(Vx, T, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx)
                                                               DSl2 = PP.DW_CalcEntropyDeparture(Vx, T0, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx)
                                                               Ec = DSl2
                                                               Dim dT_slc1 = T - T0 : If Math.Abs(dT_slc1) < 0.0000000001 Then dT_slc1 = 0.0000000001
                                                               Fc = (DSl1 - Ec) / dT_slc1
                                                           Else
                                                               Ec = 0
                                                               Fc = 0
                                                           End If
                                                       End Sub)
                    Task.WaitAll(task1, task2)

                Else
                    DSv1 = PP.DW_CalcEntropyDeparture(Vy, T, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy)
                    DSv2 = PP.DW_CalcEntropyDeparture(Vy, T0, P, PropertyPackages.State.Vapor) * PP.AUX_MMM(Vy)
                    Cc = DSv2
                    Dim dT_svc2 = T - T0 : If Math.Abs(dT_svc2) < 0.0000000001 Then dT_svc2 = 0.0000000001
                    Dc = (DSv1 - Cc) / dT_svc2
                    If T < MathEx.Common.Max(VTc, Vz) Then
                        DSl1 = PP.DW_CalcEntropyDeparture(Vx, T, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx)
                        DSl2 = PP.DW_CalcEntropyDeparture(Vx, T0, P, PropertyPackages.State.Liquid) * PP.AUX_MMM(Vx)
                        Ec = DSl2
                        Dim dT_slc2 = T - T0 : If Math.Abs(dT_slc2) < 0.0000000001 Then dT_slc2 = 0.0000000001
                        Fc = (DSl1 - Ec) / dT_slc2
                    Else
                        Ec = 0
                        Fc = 0
                    End If
                End If

                '-------------------------------------------
                ' STEP 10 - Update variables using Broyden
                '-------------------------------------------

                For i = 0 To n
                    fx(i) = (ui(i) - uic(i))
                    x(i) = ui(i)
                Next

                fx(n + 1) = (A - Ac)
                fx(n + 2) = (B - Bc)
                fx(n + 3) = (C - Cc)
                fx(n + 4) = (D - Dc)
                fx(n + 5) = (E - Ec)
                fx(n + 6) = (F - Fc)

                x(n + 1) = A
                x(n + 2) = B
                x(n + 3) = C
                x(n + 4) = D
                x(n + 5) = E
                x(n + 6) = F

                If Me.FlashSettings(Interfaces.Enums.FlashSetting.IO_FastMode) = False Then

                    For i = 0 To n
                        ui(i) = uic(i)
                    Next

                    A = Ac
                    B = Bc
                    C = Cc
                    D = Dc
                    E = Ec
                    F = Fc

                Else

                    If ecount = 0 Then
                        For i = 0 To n + 6
                            For j = 0 To n + 6
                                If i = j Then dfdx(i, j) = 1 Else dfdx(i, j) = 0
                            Next
                        Next
                        Broyden.broydn(n + 6, x, fx, dx, xbr, fbr, dfdx, 0)
                    Else
                        Broyden.broydn(n + 6, x, fx, dx, xbr, fbr, dfdx, 1)
                    End If

                    For i = 0 To n
                        ui(i) = ui(i) + dx(i)
                    Next

                    A += dx(n + 1)
                    B += dx(n + 2)
                    C += dx(n + 3)
                    D += dx(n + 4)
                    E += dx(n + 5)
                    F += dx(n + 6)

                End If

                ecount += 1

                If ecount > maxit_e Then Throw New Exception(Calculator.GetLocalString("PropPack_FlashMaxIt"))
                If Double.IsNaN(AbsSum(fx)) Then Throw New Exception(Calculator.GetLocalString("PropPack_FlashError"))

                WriteDebugInfo("PS Flash [IO]: Iteration #" & ecount & ", T = " & T)
                WriteDebugInfo("PS Flash [IO]: Iteration #" & ecount & ", VF = " & V)
                WriteDebugInfo("PS Flash [IO]: Iteration #" & ecount & ", H error = " & fr)

                If Not proppack.CurrentMaterialStream.Flowsheet Is Nothing Then proppack.CurrentMaterialStream.Flowsheet.CheckStatus()

            Loop Until AbsSum(fx) < etol

            If Abs(fr) > itol Then

                Dim Tl, Tv, Te As Double

                Te = PP.AUX_TCM(Phase.Mixture) * 0.8

                'single phase solution found (liquid only). Obtain T using single phase calculation.
                Dim x1, fx2, dfdx2 As Double

                Dim eps_sp As Double = 1.0

                ecount = 0
                If Tref = 0 Then Tref = 298.15
                x1 = Tref
                Do
                    fx2 = EntropyBalanceSPL(x1, Nothing)
                    If Math.Abs(fx2) < etol Then Exit Do
                    dfdx2 = (EntropyBalanceSPL(x1 + eps_sp, Nothing) - fx2) / eps_sp
                    If Math.Abs(dfdx2) < 1.0E-20 Then dfdx2 = -Math.Sign(fx2) * 1.0E-20
                    Dim dx_sp = fx2 / dfdx2
                    If Math.Abs(dx_sp) > 50.0 Then dx_sp = 50.0 * Math.Sign(dx_sp)
                    x1 = x1 - dx_sp
                    If x1 < 10.0 Then x1 = 10.0
                    ecount += 1
                Loop Until ecount > maxit_e Or Double.IsNaN(x1)
                Tl = x1
                Vx = Vz

                'single phase solution found (vapor only). Obtain T using single phase calculation.
                ecount = 0
                If Tref = 0 Then Tref = 298.15
                x1 = Tref
                Do
                    fx2 = EntropyBalanceSPV(x1, Nothing)
                    If Math.Abs(fx2) < etol Then Exit Do
                    dfdx2 = (EntropyBalanceSPV(x1 + eps_sp, Nothing) - fx2) / eps_sp
                    If Math.Abs(dfdx2) < 1.0E-20 Then dfdx2 = -Math.Sign(fx2) * 1.0E-20
                    Dim dx_sp2 = fx2 / dfdx2
                    If Math.Abs(dx_sp2) > 50.0 Then dx_sp2 = 50.0 * Math.Sign(dx_sp2)
                    x1 = x1 - dx_sp2
                    If x1 < 10.0 Then x1 = 10.0
                    ecount += 1
                Loop Until ecount > maxit_e Or Double.IsNaN(x1)
                Tv = x1
                Vy = Vz

                ' Select the physically meaningful single-phase solution
                Dim Te2 As Double = PP.AUX_TCM(Phase.Mixture) * 0.8
                If Not Double.IsNaN(Tl) AndAlso Tl > 0 AndAlso Tl < Te2 Then
                    T = Tl
                    L = 1.0 : V = 0.0
                    Vx = Vz
                ElseIf Not Double.IsNaN(Tv) AndAlso Tv > 0 Then
                    T = Tv
                    L = 0.0 : V = 1.0
                    Vy = Vz
                ElseIf Not Double.IsNaN(Tl) AndAlso Tl > 0 Then
                    T = Tl
                    L = 1.0 : V = 0.0
                    Vx = Vz
                Else
                    T = Tref
                End If

            End If

            d2 = Date.Now

            dt = d2 - d1

            WriteDebugInfo("PS Flash [IO]: Converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms. Error function value: " & AbsSum(fx))

            Return New Object() {L, V, Vx, Vy, T, ecount, Ki, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector}

        End Function

        Public Overrides Function Flash_PV(ByVal Vz As Double(), ByVal P As Double, ByVal V As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            If PP.AUX_IS_SINGLECOMP(Vz) Then Return Flash_PV_IO(Vz, P, V, Tref, PP, ReuseKI, PrevKi)

            'With no temperature given, a two-phase specification starts at the ideal Rachford-Rice temperature,
            'as in NestedLoops: from 0.8 x the mole-average Tc with Raoult K values the loop can end a hundred
            'kelvin away, next to the trivial solution. Bubble and dew points keep their seed and use this one
            'only to retry after a failure.
            Dim Tseed As Double = Tref
            If Tref = 0.0 AndAlso V > 0.0 AndAlso V < 1.0 Then Tseed = EstimatePVTemperature(Vz, P, V, PP)

            Try
                Return Flash_PV_IO(Vz, P, V, Tseed, PP, ReuseKI, PrevKi)
            Catch ex As Exception
                Dim Tretry As Double = EstimatePVTemperature(Vz, P, V, PP)
                If Tretry <> Tseed AndAlso Not Double.IsNaN(Tretry) Then
                    Try
                        Return Flash_PV_IO(Vz, P, V, Tretry, PP, False, Nothing)
                    Catch
                    End Try
                End If
                'near the critical point both starts can end on a stationary point that is not the equilibrium
                'split: the nested-loops flash, the default algorithm, answers if a PT flash confirms its result
                Dim rn = NestedLoopsFallback(Vz, P, 0.0, V, PP, True)
                If rn IsNot Nothing Then Return rn
                Throw ex
            End Try

        End Function

        Private Function EstimatePVTemperature(Vz As Double(), P As Double, V As Double, PP As PropertyPackages.PropertyPackage) As Double
            Dim Tsat(Vz.Length - 1) As Double
            For i As Integer = 0 To Vz.Length - 1
                Tsat(i) = PP.AUX_TSATi(P, i)
            Next
            Return NestedLoops.EstimatePVTemperature(Vz, P, V, PP, Tsat)
        End Function

        Private Function Flash_PV_IO(ByVal Vz As Double(), ByVal P As Double, ByVal V As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, ByVal ReuseKI As Boolean, ByVal PrevKi As Double()) As Object

            Dim d1, d2 As Date, dt As TimeSpan
            Dim i, j As Integer

            d1 = Date.Now

            etol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_External_Loop_Tolerance).ToDoubleFromInvariant
            maxit_e = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_External_Iterations)
            itol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Internal_Loop_Tolerance).ToDoubleFromInvariant
            maxit_i = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_Internal_Iterations)

            n = Vz.Length - 1

            proppack = PP
            Vf = V
            L = 1 - V
            Lf = 1 - Vf
            Pf = P

            ReDim Vn(n), Vx(n), Vy(n), Vp(n), ui(n), uic(n), pi(n), Ki(n), fi(n)
            Dim Vt(n), VTc(n), Tmin, Tmax As Double

            Vn = PP.RET_VNAMES()
            VTc = PP.RET_VTC
            fi = Vz.Clone

            '--------------------------------------
            ' STEP 1 - Assume u, A, B, C, D, E, F 
            '--------------------------------------

            Tmin = 0
            Tmax = 0
            If Tref = 0 Then
                i = 0
                Tref = 0
                Do
                    Tref += 0.8 * Vz(i) * VTc(i)
                    Tmin += 0.1 * Vz(i) * VTc(i)
                    Tmax += 2.0 * Vz(i) * VTc(i)
                    i += 1
                Loop Until i = n + 1
            Else
                Tmin = Tref - 50
                Tmax = Tref + 50
            End If

            Dim fx(n + 2), x(n + 2), dfdx(n + 2, n + 2), dx(n + 2), xbr(n + 2), fbr(n + 2) As Double

            T = Tref
            T_ = T - 2
            T0 = T - 5

            If PP.AUX_IS_SINGLECOMP(Vz) Then
                i = 0
                T = 0
                Do
                    T += Vz(i) * PP.AUX_TSATi(P, i)
                    i += 1
                Loop Until i = n + 1
                i = 0
                Do
                    Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                    Ki(i) = Vp(i) / P
                    i += 1
                Loop Until i = n + 1
                Vx = Vz
                Vy = Vz
                GoTo final
            End If

            '----------------------------------------
            ' STEP 1.1 - Estimate K, Vx, Vy, V and L 
            '----------------------------------------

            'Calculate Ki`s

            If Not ReuseKI Then
                i = 0
                Do
                    Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                    Ki(i) = Vp(i) / P
                    i += 1
                Loop Until i = n + 1
            Else
                If Not PP.AUX_CheckTrivial(PrevKi, 0.01, Vz) Then
                    For i = 0 To n
                        Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                        Ki(i) = PrevKi(i)
                    Next
                Else
                    i = 0
                    Do
                        Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                        Ki(i) = Vp(i) / P
                        i += 1
                    Loop Until i = n + 1
                End If
            End If

            i = 0
            Do
                If Vz(i) <> 0 Then
                    Vy(i) = Vz(i) * Ki(i) / ((Ki(i) - 1) * V + 1)
                    Vx(i) = Vy(i) / Ki(i)
                Else
                    Vy(i) = 0
                    Vx(i) = 0
                End If
                i += 1
            Loop Until i = n + 1

            i = 0
            soma_x = 0
            soma_y = 0
            Do
                soma_x = soma_x + Vx(i)
                soma_y = soma_y + Vy(i)
                i = i + 1
            Loop Until i = n + 1
            i = 0
            Do
                Vx(i) = Vx(i) / soma_x
                Vy(i) = Vy(i) / soma_y
                i = i + 1
            Loop Until i = n + 1

            'the three reference K values from one compound, the one closest to 1 at T: picked separately, the
            'finite difference could compare two compounds
            Dim K_ As Double() = PP.DW_CalcKvalue(Vx, Vy, T_, P)
            Dim K0 As Double() = PP.DW_CalcKvalue(Vx, Vy, T0, P)
            Dim Kt As Double() = PP.DW_CalcKvalue(Vx, Vy, T, P)
            Dim jb As Integer = CalcKbj1Index(Kt)
            Kb_ = RefK(K_(jb))
            Kb0 = RefK(K0(jb))
            Kb = RefK(Kt(jb))

            B = Log(Kb_ / Kb) / (1 / T_ - 1 / T)
            A = Log(Kb) - B * (1 / T - 1 / T0)

            For i = 0 To n
                If Ki(i) > 0 AndAlso Kb > 0 Then
                    ui(i) = Log(Ki(i) / Kb)
                Else
                    ui(i) = 0.0
                End If
            Next

            Dim RLoop As Boolean = True

            If V = 0.0# Or V = 1.0# Then RLoop = False

            ecount = 0

            Do

                '--------------------------------------------------------------
                ' STEPS 2, 3, 4, 5, 6, 7 and 8 - Calculate R and Energy Balance
                '--------------------------------------------------------------

                R = Kb * V / (Kb * V + Kb0 * L)

                If RLoop Then

                    R = SolveR(AddressOf LiquidFractionBalance, R)

                Else

                    For i = 0 To n
                        Dim denom_pi = 1 - R + Kb0 * R * Exp(ui(i))
                        If Math.Abs(denom_pi) < 1.0E-30 Then denom_pi = 1.0E-30
                        pi(i) = fi(i) / denom_pi
                    Next

                    Dim sumpi As Double = 0
                    Dim sumeuipi As Double = 0

                    For i = 0 To n
                        sumpi += pi(i)
                        sumeuipi += Exp(ui(i)) * pi(i)
                    Next

                    Kb = sumpi / sumeuipi

                    Dim Tant As Double = T
                    T = 1 / T0 + (Log(Kb) - A) / B
                    T = 1 / T

                    For i = 0 To n
                        Vx(i) = pi(i) / sumpi
                        Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
                    Next

                End If

                'At this point, we have converged T for the simplified model. Proceed to step 9.

                '----------------------------------------------------------
                ' STEP 9 - Rigorous model Enthalpy and K-values calculation
                '----------------------------------------------------------

                Ki = PP.DW_CalcKvalue(Vx, Vy, T, P)
                'Kb_ = CalcKbj1(PP.DW_CalcKvalue(Vx, Vy, T_, P))

                For i = 0 To n
                    'a compound at z = 0 keeps its variable: it adds nothing to the error or to the update
                    If fi(i) = 0.0 Then uic(i) = ui(i) Else uic(i) = Log(Ki(i) / Kb)
                Next

                Bc = Log(Kb_ / Kb) / (1 / T_ - 1 / T)
                Ac = Log(Kb) - Bc * (1 / T - 1 / T0)

                '-------------------------------------------
                ' STEP 10 - Update variables using Broyden
                '-------------------------------------------

                For i = 0 To n
                    fx(i) = (ui(i) - uic(i))
                    x(i) = ui(i)
                Next
                fx(n + 1) = (A - Ac)
                fx(n + 2) = (B - Bc)
                x(n + 1) = A
                x(n + 2) = B

                If ecount = 0 Then
                    For i = 0 To n + 2
                        For j = 0 To n + 2
                            If i = j Then dfdx(i, j) = 1 Else dfdx(i, j) = 0
                        Next
                    Next
                    Broyden.broydn(n + 2, x, fx, dx, xbr, fbr, dfdx, 0)
                Else
                    Broyden.broydn(n + 2, x, fx, dx, xbr, fbr, dfdx, 1)
                End If


                Dim bo2 As New BrentOpt.BrentMinimize
                bo2.DefineFuncDelegate(AddressOf MinimizeError)
                Dim alpha As Double = 1.0#, err As Double

                tmpdx = dx.Clone
                currx = x.Clone

                ReDim refx(n + 2)

                For i = 0 To n
                    refx(i) = uic(i)
                Next
                refx(n + 1) = Ac
                refx(n + 2) = Bc

                err = 0
                If Me.FlashSettings(Interfaces.Enums.FlashSetting.IO_FastMode) = False Then err = bo2.brentoptimize(0, 2, 0.0001, alpha)

                For i = 0 To n
                    ui(i) = ui(i) + alpha * dx(i)
                Next
                A += alpha * dx(n + 1)
                B += alpha * dx(n + 2)

                'For i = 0 To n
                '    ui(i) = uic(i)
                'Next
                'A = Ac
                'B = Bc

                ecount += 1

                If ecount > maxit_e Then
                    Throw New Exception(Calculator.GetLocalString("PropPack_FlashMaxIt"))
                End If
                If Double.IsNaN(AbsSum(fx)) Then
                    Throw New Exception(Calculator.GetLocalString("PropPack_FlashError"))
                End If

                WriteDebugInfo("PV Flash [IO]: Iteration #" & ecount & ", T = " & T & ", VF = " & V)
                WriteDebugInfo("PV Flash [IO]: Iteration #" & ecount & ", Damping Factor = " & alpha)

                If Not proppack.CurrentMaterialStream.Flowsheet Is Nothing Then proppack.CurrentMaterialStream.Flowsheet.CheckStatus()

            Loop Until AbsSum(fx) < etol * (fi.Where(Function(zi) zi <> 0.0).Count() + 1)

final:      d2 = Date.Now

            dt = d2 - d1

            'a single compound skips the loop (T is its saturation temperature) and its K values are 1 by definition
            If Not PP.AUX_IS_SINGLECOMP(Vz) Then
                If PP.AUX_CheckTrivial(Ki, 0.01, Vz) Then Throw New Exception(L10n.T("PV Flash [IO]: Invalid result: converged to the trivial solution (T = {0} ).", T))
                If NearTrivialRejected(Vz, P, T, V, Ki, PP) Then Throw New Exception(L10n.T("PV Flash [IO]: Invalid result: converged next to the trivial solution (T = {0} ).", T))
            End If
            If SaturationPointRejected(Vz, T, P, V, Vx, Vy, PP) Then Throw New Exception(L10n.T("PV Flash [IO]: Invalid result: the feed doesn't have an incipient phase at T = {0} K (not a saturation point).", T))

            WriteDebugInfo("PV Flash [IO]: Converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms. Error function value: " & AbsSum(fx))

            Return New Object() {L, V, Vx, Vy, T, ecount, Ki, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector}

        End Function

        Public Overrides Function Flash_TV(ByVal Vz As Double(), ByVal T As Double, ByVal V As Double, ByVal Pref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            If PP.AUX_IS_SINGLECOMP(Vz) Then Return Flash_TV_IO(Vz, T, V, Pref, PP, ReuseKI, PrevKi)

            'The Kb model is fitted to the EOS K values at the starting pressure. Far from the answer they can be
            'all near 1 (the feed takes the vapour root as the liquid), the slope comes out near 1 and the pressure
            'update divides by zero; after a failure the loop starts again from the ideal (Raoult) pressure of the
            'specification, and then the nested-loops flash answers if a PT flash confirms its result.
            Try
                Return Flash_TV_IO(Vz, T, V, Pref, PP, ReuseKI, PrevKi)
            Catch ex As Exception
                Dim Pretry As Double = EstimateTVPressure(Vz, T, V, PP)
                If Pretry <> Pref AndAlso Pretry > 0.0 AndAlso Not Double.IsInfinity(Pretry) Then
                    Try
                        Return Flash_TV_IO(Vz, T, V, Pretry, PP, False, Nothing)
                    Catch
                    End Try
                End If
                Dim rn = NestedLoopsFallback(Vz, 0.0, T, V, PP, False)
                If rn IsNot Nothing Then Return rn
                Throw ex
            End Try

        End Function

        ''' <summary>
        ''' Pressure at which the ideal (Raoult) K values meet the specified vapour fraction at T.
        ''' </summary>
        ''' <remarks>
        ''' Above its critical temperature a compound's vapour pressure correlation is an extrapolation (hydrogen
        ''' at 140 K gives 2E+5 bar); the Wilson estimate stands in for it there.
        ''' </remarks>
        Private Function EstimateTVPressure(Vz As Double(), T As Double, V As Double, PP As PropertyPackages.PropertyPackage) As Double
            Dim nc As Integer = Vz.Length - 1
            Dim Tc = PP.RET_VTC(), Pc = PP.RET_VPC(), w = PP.RET_VW()
            Dim Ps(nc) As Double
            For i As Integer = 0 To nc
                If T < Tc(i) Then Ps(i) = PP.AUX_PVAPi(i, T) Else Ps(i) = Pc(i) * Exp(5.373 * (1 + w(i)) * (1 - Tc(i) / T))
            Next
            Dim present = Enumerable.Range(0, nc + 1).Where(Function(i) Vz(i) > 0.0 AndAlso Ps(i) > 0.0).ToArray()
            If present.Length = 0 Then Return 0.0
            If V <= 0.0 Then Return present.Sum(Function(i) Vz(i) * Ps(i))
            If V >= 1.0 Then Return 1.0 / present.Sum(Function(i) Vz(i) / Ps(i))
            'Rachford-Rice in P, decreasing in P between the lowest and the highest vapour pressure
            Dim lo As Double = present.Min(Function(i) Ps(i)), hi As Double = present.Max(Function(i) Ps(i)), m As Double = lo
            For k As Integer = 1 To 200
                m = Sqrt(lo * hi)
                If present.Sum(Function(i) Vz(i) * (Ps(i) / m - 1) / (1 + V * (Ps(i) / m - 1))) > 0.0 Then lo = m Else hi = m
                If hi / lo < 1.0000001 Then Exit For
            Next
            Return m
        End Function

        Private Function Flash_TV_IO(ByVal Vz As Double(), ByVal T As Double, ByVal V As Double, ByVal Pref As Double, ByVal PP As PropertyPackages.PropertyPackage, ByVal ReuseKI As Boolean, ByVal PrevKi As Double()) As Object

            Dim d1, d2 As Date, dt As TimeSpan
            Dim i, j As Integer

            d1 = Date.Now

            etol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_External_Loop_Tolerance).ToDoubleFromInvariant
            maxit_e = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_External_Iterations)

            n = Vz.Length - 1

            proppack = PP
            Vf = V
            L = 1 - V
            Lf = 1 - Vf
            Tf = T

            ReDim Vn(n), Vx(n), Vy(n), Vp(n), ui(n), uic(n), pi(n), Ki(n), fi(n)

            Dim VTc = PP.RET_VTC()

            Vn = PP.RET_VNAMES()
            fi = Vz.Clone

            If Pref = 0 Then
                i = 0
                Do
                    If T / VTc(i) <= 0.9 Then
                        Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                    End If
                    i += 1
                Loop Until i = n + 1
                ' vapour pressures of the compounds present only: one at z = 0 says nothing about this mixture
                ' and with a vapour pressure: above 0.9 Tc it is left at zero, and a zero Pmin gives P = 0 at V = 1
                Dim Vpz = Enumerable.Range(0, n + 1).Where(Function(q) Vz(q) <> 0.0 AndAlso Vp(q) > 0.0).Select(Function(q) Vp(q)).ToArray()
                'every compound present above 0.9 Tc: start from the ideal pressure (Common.Min of the all-zero Vp read
                'past its end)
                If Vpz.Length = 0 Then Vpz = {EstimateTVPressure(Vz, T, V, PP)}

                Pmin = Common.Min(Vpz)
                Pmax = Common.Max(Vpz)
                Pref = Pmin + (1 - V) * (Pmax - Pmin)
            Else
                Pmin = Pref * 0.8
                Pmax = Pref * 1.2
            End If

            Dim fx(n + 2), x(n + 2), dfdx(n + 2, n + 2), dx(n + 2), xbr(n + 2), fbr(n + 2) As Double

            P = Pref
            P_ = Pref * 1.05
            P0 = Pref * 0.95

            If PP.AUX_IS_SINGLECOMP(Vz) Then
                i = 0
                P = 0
                Do
                    Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                    P += Vz(i) * Vp(i)
                    Ki(i) = Vz(i)
                    i += 1
                Loop Until i = n + 1
                Vx = Vz
                Vy = Vz
                GoTo final
            End If

            '----------------------------------------
            ' STEP 1.1 - Estimate K, Vx, Vy, V and L 
            '----------------------------------------

            'Calculate Ki`s

            If Not ReuseKI Then
                i = 0
                Do
                    Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                    Ki(i) = Vp(i) / P
                    i += 1
                Loop Until i = n + 1
            Else
                If Not PP.AUX_CheckTrivial(PrevKi, 0.01, Vz) And Not Double.IsNaN(PrevKi(0)) Then
                    For i = 0 To n
                        Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                        Ki(i) = PrevKi(i)
                    Next
                Else
                    i = 0
                    Do
                        Vp(i) = PP.AUX_PVAPi(Vn(i), T)
                        Ki(i) = Vp(i) / P
                        i += 1
                    Loop Until i = n + 1
                End If
            End If

            i = 0
            Do
                If Vz(i) <> 0 Then
                    Vy(i) = Vz(i) * Ki(i) / ((Ki(i) - 1) * V + 1)
                    Vx(i) = Vy(i) / Ki(i)
                Else
                    Vy(i) = 0
                    Vx(i) = 0
                End If
                i += 1
            Loop Until i = n + 1

            i = 0
            soma_x = 0
            soma_y = 0
            Do
                soma_x = soma_x + Vx(i)
                soma_y = soma_y + Vy(i)
                i = i + 1
            Loop Until i = n + 1
            i = 0
            Do
                Vx(i) = Vx(i) / soma_x
                Vy(i) = Vy(i) / soma_y
                i = i + 1
            Loop Until i = n + 1

            'the three reference K values from one compound, the one closest to 1 at P: picked separately, the
            'slope B compared two compounds (and is never updated in the loop)
            Dim K0 As Double() = PP.DW_CalcKvalue(Vx, Vy, T, P0)
            Dim K_ As Double() = PP.DW_CalcKvalue(Vx, Vy, T, P_)
            Dim Kp As Double() = PP.DW_CalcKvalue(Vx, Vy, T, P)
            Dim jb As Integer = CalcKbj1Index(Kp)
            Kb0 = RefK(K0(jb))
            Kb_ = RefK(K_(jb))
            Kb = RefK(Kp(jb))

            B = Log(Kb_ * P_ / (Kb0 * P0)) / Log(P_ / P0)
            A = Log(Kb * P) - B * Log(P / P0)

            For i = 0 To n
                If Ki(i) > 0 AndAlso Kb > 0 Then
                    ui(i) = Log(Ki(i) / Kb)
                Else
                    ui(i) = 0.0
                End If
            Next

            Dim RLoop As Boolean = True

            If V = 0.0# Or V = 1.0# Then RLoop = False

            ecount = 0

            Do

                '--------------------------------------------------------------
                ' STEPS 2, 3, 4, 5, 6, 7 and 8 - Calculate R and Energy Balance
                '--------------------------------------------------------------

                R = Kb * V / (Kb * V + Kb0 * L)

                If RLoop Then

                    R = SolveR(AddressOf LiquidFractionBalanceP, R)

                Else

                    For i = 0 To n
                        Dim denom_pi = 1 - R + Kb0 * R * Exp(ui(i))
                        If Math.Abs(denom_pi) < 1.0E-30 Then denom_pi = 1.0E-30
                        pi(i) = fi(i) / denom_pi
                    Next

                    Dim sumpi As Double = 0
                    Dim sumeuipi As Double = 0

                    For i = 0 To n
                        sumpi += pi(i)
                        sumeuipi += Exp(ui(i)) * pi(i)
                    Next

                    Kb = sumpi / sumeuipi

                    P = Exp((A - Log(Kb) - B * Log(P0)) / (1 - B))

                    'If Double.IsNaN(P) Then P = Pref * 1.01
                    'If P < Pmin * 0.8 Then
                    '    P = Pmin * 0.8 + 101325
                    'ElseIf P > Pmax * 1.2 Then
                    '    P = Pmax * 1.2 - 101325
                    'End If

                    For i = 0 To n
                        Vx(i) = pi(i) / sumpi
                        Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
                    Next

                End If

                'At this point, we have converged T for the simplified model. Proceed to step 9.

                '----------------------------------------------------------
                ' STEP 9 - Rigorous model Enthalpy and K-values calculation
                '----------------------------------------------------------

                Ki = PP.DW_CalcKvalue(Vx, Vy, T, P)
                'Kb_ = CalcKbj1(PP.DW_CalcKvalue(Vx, Vy, T, P_))

                For i = 0 To n
                    'a compound at z = 0 keeps its variable: it adds nothing to the error or to the update
                    If fi(i) = 0.0 Then uic(i) = ui(i) Else uic(i) = Log(Ki(i) / Kb)
                Next

                Bc = Log(Kb_ * P_ / (Kb0 * P0)) / Log(P_ / P0)
                Ac = Log(Kb * P) - Bc * Log(P / P0)

                '-------------------------------------------
                ' STEP 10 - Update variables using Broyden
                '-------------------------------------------

                For i = 0 To n
                    fx(i) = (ui(i) - uic(i))
                    x(i) = ui(i)
                Next
                fx(n + 1) = (A - Ac)
                fx(n + 2) = (B - Bc)
                x(n + 1) = A
                x(n + 2) = B

                If ecount = 0 Then
                    For i = 0 To n + 2
                        For j = 0 To n + 2
                            If i = j Then dfdx(i, j) = 1 Else dfdx(i, j) = 0
                        Next
                    Next
                    Broyden.broydn(n + 2, x, fx, dx, xbr, fbr, dfdx, 0)
                Else
                    Broyden.broydn(n + 2, x, fx, dx, xbr, fbr, dfdx, 1)
                End If

                Dim bo2 As New BrentOpt.BrentMinimize
                bo2.DefineFuncDelegate(AddressOf MinimizeError)
                Dim alpha As Double = 1.0#, err As Double

                tmpdx = dx.Clone
                currx = x.Clone

                ReDim refx(n + 2)

                For i = 0 To n
                    refx(i) = uic(i)
                Next
                refx(n + 1) = Ac
                refx(n + 2) = Bc

                err = 0
                If Me.FlashSettings(Interfaces.Enums.FlashSetting.IO_FastMode) = False Then err = bo2.brentoptimize(0, 2, 0.0001, alpha)

                For i = 0 To n
                    ui(i) = ui(i) + alpha * dx(i)
                Next
                A += alpha * dx(n + 1)
                B += alpha * dx(n + 2)

                ecount += 1

                If ecount > maxit_e Then Throw New Exception(Calculator.GetLocalString("PropPack_FlashMaxIt"))
                If Double.IsNaN(AbsSum(fx)) Then Throw New Exception(Calculator.GetLocalString("PropPack_FlashError"))

                WriteDebugInfo("TV Flash [IO]: Iteration #" & ecount & ", P = " & P & ", VF = " & V)
                WriteDebugInfo("TV Flash [IO]: Iteration #" & ecount & ", Damping Factor = " & alpha)



            Loop Until AbsSum(fx) < etol * (fi.Where(Function(zi) zi <> 0.0).Count() + 1)

final:      d2 = Date.Now

            dt = d2 - d1

            'a single compound skips the loop (P is its vapour pressure) and its K values are 1 by definition
            If Not PP.AUX_IS_SINGLECOMP(Vz) Then
                If PP.AUX_CheckTrivial(Ki, 0.01, Vz) Then Throw New Exception(L10n.T("TV Flash [IO]: Invalid result: converged to the trivial solution (P = {0} ).", P))
                If NearTrivialRejected(Vz, P, T, V, Ki, PP) Then Throw New Exception(L10n.T("TV Flash [IO]: Invalid result: converged next to the trivial solution (P = {0} ).", P))
            End If
            If SaturationPointRejected(Vz, T, P, V, Vx, Vy, PP) Then Throw New Exception(L10n.T("TV Flash [IO]: Invalid result: the feed doesn't have an incipient phase at P = {0} Pa (not a saturation point).", P))

            WriteDebugInfo("TV Flash [IO]: Converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms. Error function value: " & AbsSum(fx))

            Return New Object() {L, V, Vx, Vy, P, ecount, Ki, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector}

        End Function

        ''' <summary>
        ''' Solves the inner-loop balance L(R) = Lf of the PV and TV flashes for R in [0, 1].
        ''' </summary>
        ''' <remarks>
        ''' L falls monotonically from 1 at R = 0 to 0 at R = 1, so [0, 1] brackets the root for 0 &lt; Lf &lt; 1.
        ''' Newton steps (forward difference, as before) are taken while they stay inside the bracket, bisection
        ''' otherwise: the clamped Newton could bounce between R = 0 and R = 1 and stop on an end. The balance is
        ''' evaluated last at the returned R, so T (or P), the compositions and L left in the fields belong to
        ''' that R and not to the R + 0.001 of the derivative.
        ''' </remarks>
        Private Function SolveR(balance As Func(Of Double, Double), R As Double) As Double
            Dim lo As Double = 0.0, hi As Double = 1.0
            Dim fr, dfr, Rn, h As Double
            If Not (R >= 0.0 AndAlso R <= 1.0) Then R = 0.5
            For icount As Integer = 0 To maxit_i
                fr = balance(R)
                If Abs(fr) < 0.0000000001 Then Return R
                If fr > 0.0 Then lo = R Else hi = R
                h = If(R + 0.001 <= 1.0, 0.001, -0.001)
                dfr = (balance(R + h) - fr) / h
                Rn = R - fr / dfr
                If Not (Rn > lo AndAlso Rn < hi) Then Rn = 0.5 * (lo + hi)
                R = Rn
                If hi - lo < 0.000000000000001 Then Exit For
            Next
            balance(R)
            Return R
        End Function

        ''' <summary>
        ''' True when a PV/TV result lies next to the trivial solution or near the critical point and a PT flash at
        ''' it does not confirm it.
        ''' </summary>
        ''' <remarks>
        ''' Near the critical region the inside-out equations also hold at stationary points that are not the
        ''' equilibrium split (both phases almost the feed, or a split a PT flash does not find), and the loop
        ''' converges there as readily as on the real one; with the outer tolerance of the flash settings a
        ''' near-critical split also lands some tenths of a kelvin away. Results whose K values span less than
        ''' NearCriticalLnKSpan in ln K are checked with PTConfirms.
        ''' </remarks>
        Private Function NearTrivialRejected(Vz As Double(), P As Double, T As Double, V As Double, K As Double(), PP As PropertyPackages.PropertyPackage) As Boolean
            Dim lnK = Enumerable.Range(0, Vz.Length).Where(Function(i) Vz(i) <> 0.0 AndAlso K(i) > 0.0).Select(Function(i) Log(K(i))).ToArray()
            If lnK.Length = 0 OrElse lnK.Max() - lnK.Min() >= NearCriticalLnKSpan Then Return False
            Return Not PTConfirms(Vz, P, T, V, PP)
        End Function

        ''' <summary>ln K span below which a PV/TV result is confirmed with a PT flash.</summary>
        Private Const NearCriticalLnKSpan As Double = 1.5

        ''' <summary>
        ''' True when a PT flash at (T, P) gives the vapour fraction V: a two-phase V within 0.01, or within a quarter
        ''' of the smaller phase fraction when that is less; a bubble or dew point within 0.01.
        ''' </summary>
        ''' <remarks>
        ''' The PT flash runs to 1E-7 with up to 1000 iterations: with the default 1E-4 it is itself off by up to
        ''' 0.06 near the critical point (a correct CO2/N2 dew point came out at V = 0.94) or stops at 100.
        ''' </remarks>
        Private Function PTConfirms(Vz As Double(), P As Double, T As Double, V As Double, PP As PropertyPackages.PropertyPackage) As Boolean
            Dim tol As Double = If(V > 0.0 AndAlso V < 1.0, Math.Min(0.01, 0.25 * Math.Min(V, 1.0 - V)), 0.01)
            Dim ptsettings As New Dictionary(Of Interfaces.Enums.FlashSetting, String)(FlashSettings)
            ptsettings(Interfaces.Enums.FlashSetting.PTFlash_External_Loop_Tolerance) = "0.0000001"
            ptsettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_External_Iterations) = "1000"
            Dim pt As New BostonBrittInsideOut With {.FlashSettings = ptsettings}
            Try
                Return Abs(CDbl(pt.Flash_PT(Vz, P, T, PP)(1)) - V) <= tol
            Catch ex As Exception
                Return False
            End Try
        End Function

        ''' <summary>
        ''' The nested-loops PV (TV) flash, returned only when it is an equilibrium state that a PT flash confirms;
        ''' Nothing otherwise.
        ''' </summary>
        ''' <remarks>
        ''' The K values at the result have to reproduce y/x within 0.01 in ln K, they must not be trivial, and
        ''' PTConfirms must accept it wherever its K values lie: near the critical point the nested-loops flash
        ''' also returns saturation points where the feed is two-phase.
        ''' </remarks>
        Private Function NestedLoopsFallback(Vz As Double(), P As Double, T As Double, V As Double, PP As PropertyPackages.PropertyPackage, pv As Boolean) As Object
            Try
                Dim nl As New NestedLoops() With {.FlashSettings = Me.FlashSettings}
                Dim res As Object() = If(pv, nl.Flash_PV(Vz, P, V, 0.0, PP), nl.Flash_TV(Vz, T, V, 0.0, PP))
                If pv Then T = Convert.ToDouble(res(4)) Else P = Convert.ToDouble(res(4))
                Dim x = DirectCast(res(2), Double()), y = DirectCast(res(3), Double())
                If Double.IsNaN(T) OrElse Double.IsNaN(P) OrElse T <= 0.0 OrElse P <= 0.0 Then Return Nothing
                If Abs(Convert.ToDouble(res(1)) - V) > 0.000001 Then Return Nothing
                Dim K = PP.DW_CalcKvalue(x, y, T, P)
                For i As Integer = 0 To Vz.Length - 1
                    If Vz(i) = 0.0 Then Continue For
                    If Not (x(i) > 0.0 AndAlso y(i) > 0.0 AndAlso K(i) > 0.0) Then Return Nothing
                    If Abs(Log(K(i)) - Log(y(i) / x(i))) > 0.01 Then Return Nothing
                Next
                If PP.AUX_CheckTrivial(K, 0.01, Vz) Then Return Nothing
                If Not PTConfirms(Vz, P, T, V, PP) Then Return Nothing
                Return res
            Catch ex As Exception
                Return Nothing
            End Try
        End Function

        Private Function LiquidFractionBalance(ByVal R As Double) As Double

            Dim i As Integer

            For i = 0 To n
                Dim denom_pi = 1 - R + Kb0 * R * Exp(ui(i))
                If Math.Abs(denom_pi) < 1.0E-30 Then denom_pi = 1.0E-30
                pi(i) = fi(i) / denom_pi
            Next

            Dim sumpi As Double = 0
            Dim sumeuipi As Double = 0

            For i = 0 To n
                sumpi += pi(i)
                sumeuipi += Exp(ui(i)) * pi(i)
            Next

            Kb = sumpi / sumeuipi

            Dim Tant As Double = T
            T = 1 / T0 + (Log(Kb) - A) / B
            T = 1 / T

            'If T < Tmin Then T = Tmin
            'If T > Tmax Then T = Tmax

            For i = 0 To n
                Vx(i) = pi(i) / sumpi
                Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
            Next

            L = (1 - R) * sumpi
            V = 1 - L

            Dim eberror As Double = L - Lf

            Return eberror

        End Function

        Private Function LiquidFractionBalanceP(ByVal R As Double) As Double

            Dim i As Integer

            For i = 0 To n
                Dim denom_pi = 1 - R + Kb0 * R * Exp(ui(i))
                If Math.Abs(denom_pi) < 1.0E-30 Then denom_pi = 1.0E-30
                pi(i) = fi(i) / denom_pi
            Next

            Dim sumpi As Double = 0
            Dim sumeuipi As Double = 0

            For i = 0 To n
                sumpi += pi(i)
                sumeuipi += Exp(ui(i)) * pi(i)
            Next

            Kb = sumpi / sumeuipi

            P = Exp((A - Log(Kb) - B * Log(P0)) / (1 - B))

            For i = 0 To n
                Vx(i) = pi(i) / sumpi
                Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
            Next

            L = (1 - R) * sumpi
            V = 1 - L

            Dim eberror As Double = L - Lf

            Return eberror

        End Function

        Private Function EnergyBalance(ByVal R As Double) As Double

            Dim i As Integer

            For i = 0 To n
                Dim denom_pi = 1 - R + Kb0 * R * Exp(ui(i))
                If Math.Abs(denom_pi) < 1.0E-30 Then denom_pi = 1.0E-30
                pi(i) = fi(i) / denom_pi
            Next

            Dim sumpi As Double = 0
            Dim sumeuipi As Double = 0

            For i = 0 To n
                sumpi += pi(i)
                sumeuipi += Exp(ui(i)) * pi(i)
            Next

            Kb = sumpi / sumeuipi

            If Math.Abs(B) > 1.0E-30 Then
                T = 1 / T_ + (Log(Kb) - A) / B
            Else
                T = 1 / T_
            End If
            If Math.Abs(T) > 1.0E-30 Then T = 1 / T Else T = 1.0E+30
            If T < 10.0 Then T = 10.0
            If T > 10000.0 Then T = 10000.0
            If Double.IsNaN(T) Then T = 1 / T_

            For i = 0 To n
                Vx(i) = pi(i) / sumpi
                Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
            Next

            L = (1 - R) * sumpi
            V = 1 - L

            DHv = C + D * (T - T0)
            DHl = E + F * (T - T0)

            If Double.IsNaN(DHl) Then DHl = 0

            Hvid = proppack.RET_Hid(298.15, T, Vy) * proppack.AUX_MMM(Vy) / 1000
            Hlid = proppack.RET_Hid(298.15, T, Vx) * proppack.AUX_MMM(Vx) / 1000

            Dim eberror As Double = Hf / 1000 - L * (DHl + Hlid) - V * (DHv + Hvid)

            If Not proppack.CurrentMaterialStream.Flowsheet Is Nothing Then proppack.CurrentMaterialStream.Flowsheet.CheckStatus()

            Return eberror

        End Function

        Private Function EnergyBalanceAbs(ByVal R As Double) As Double

            Dim i As Integer

            For i = 0 To n
                Dim denom_pi = 1 - R + Kb0 * R * Exp(ui(i))
                If Math.Abs(denom_pi) < 1.0E-30 Then denom_pi = 1.0E-30
                pi(i) = fi(i) / denom_pi
            Next

            Dim sumpi As Double = 0
            Dim sumeuipi As Double = 0

            For i = 0 To n
                sumpi += pi(i)
                sumeuipi += Exp(ui(i)) * pi(i)
            Next

            Kb = sumpi / sumeuipi

            If Math.Abs(B) > 1.0E-30 Then
                T = 1 / T_ + (Log(Kb) - A) / B
            Else
                T = 1 / T_
            End If
            If Math.Abs(T) > 1.0E-30 Then T = 1 / T Else T = 1.0E+30
            If T < 10.0 Then T = 10.0
            If T > 10000.0 Then T = 10000.0
            If Double.IsNaN(T) Then T = 1 / T_

            For i = 0 To n
                Vx(i) = pi(i) / sumpi
                Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
            Next

            L = (1 - R) * sumpi
            V = 1 - L

            DHv = C + D * (T - T0)
            DHl = E + F * (T - T0)

            If Double.IsNaN(DHl) Then DHl = 0

            Hvid = proppack.RET_Hid(298.15, T, Vy) * proppack.AUX_MMM(Vy) / 1000
            Hlid = proppack.RET_Hid(298.15, T, Vx) * proppack.AUX_MMM(Vx) / 1000

            Dim eberror As Double = Hf / 1000 - L * (DHl + Hlid) - V * (DHv + Hvid)

            If Not proppack.CurrentMaterialStream.Flowsheet Is Nothing Then proppack.CurrentMaterialStream.Flowsheet.CheckStatus()

            Return Abs(eberror)

        End Function

        Private Function EnergyBalanceSPL(ByVal T As Double, ByVal otherargs As Object) As Double

            If Not proppack.CurrentMaterialStream.Flowsheet Is Nothing Then proppack.CurrentMaterialStream.Flowsheet.CheckStatus()

            Dim HL, balerror As Double

            HL = proppack.DW_CalcEnthalpy(fi, T, Pf, PropertyPackages.State.Liquid) * proppack.AUX_MMM(fi)

            balerror = Hf - HL

            WriteDebugInfo("PH Flash [IO]: Iteration #" & ecount & ", T = " & T)
            WriteDebugInfo("PH Flash [IO]: Iteration #" & ecount & ", VF = 0 (SP)")
            WriteDebugInfo("PH Flash [IO]: Iteration #" & ecount & ", H error = " & balerror)

            Return balerror


        End Function

        Private Function EnergyBalanceSPV(ByVal T As Double, ByVal otherargs As Object) As Double

            If Not proppack.CurrentMaterialStream.Flowsheet Is Nothing Then proppack.CurrentMaterialStream.Flowsheet.CheckStatus()

            Dim HV, balerror As Double

            HV = proppack.DW_CalcEnthalpy(fi, T, Pf, PropertyPackages.State.Vapor) * proppack.AUX_MMM(fi)

            balerror = Hf - HV

            WriteDebugInfo("PH Flash [IO]: Iteration #" & ecount & ", T = " & T)
            WriteDebugInfo("PH Flash [IO]: Iteration #" & ecount & ", VF = 1 (SP)")
            WriteDebugInfo("PH Flash [IO]: Iteration #" & ecount & ", H error = " & balerror)

            Return balerror


        End Function

        Private Function EntropyBalance(ByVal R As Double) As Double

            Dim i As Integer

            For i = 0 To n
                Dim denom_pi = 1 - R + Kb0 * R * Exp(ui(i))
                If Math.Abs(denom_pi) < 1.0E-30 Then denom_pi = 1.0E-30
                pi(i) = fi(i) / denom_pi
            Next

            Dim sumpi As Double = 0
            Dim sumeuipi As Double = 0

            For i = 0 To n
                sumpi += pi(i)
                sumeuipi += Exp(ui(i)) * pi(i)
            Next

            Kb = sumpi / sumeuipi

            If Math.Abs(B) > 1.0E-30 Then
                T = 1 / T_ + (Log(Kb) - A) / B
            Else
                T = 1 / T_
            End If
            If Math.Abs(T) > 1.0E-30 Then T = 1 / T Else T = 1.0E+30
            If T < 10.0 Then T = 10.0
            If T > 10000.0 Then T = 10000.0
            If Double.IsNaN(T) Then T = 1 / T_

            'If T < Tmin Then T = Tmin
            'If T > Tmax Then T = Tmax

            For i = 0 To n
                Vx(i) = pi(i) / sumpi
                Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
            Next

            L = (1 - R) * sumpi
            V = 1 - L

            DSv = C + D * (T - T0)
            DSl = E + F * (T - T0)

            Svid = proppack.RET_Sid(298.15, T, Pf, Vy) * proppack.AUX_MMM(Vy)
            Slid = proppack.RET_Sid(298.15, T, Pf, Vx) * proppack.AUX_MMM(Vx)

            Dim eberror As Double = Sf - L * (DSl + Slid) - V * (DSv + Svid)
            If Not proppack.CurrentMaterialStream.Flowsheet Is Nothing Then proppack.CurrentMaterialStream.Flowsheet.CheckStatus()

            Return eberror

        End Function

        Private Function EntropyBalanceAbs(ByVal R As Double) As Double

            Dim i As Integer

            For i = 0 To n
                Dim denom_pi = 1 - R + Kb0 * R * Exp(ui(i))
                If Math.Abs(denom_pi) < 1.0E-30 Then denom_pi = 1.0E-30
                pi(i) = fi(i) / denom_pi
            Next

            Dim sumpi As Double = 0
            Dim sumeuipi As Double = 0

            For i = 0 To n
                sumpi += pi(i)
                sumeuipi += Exp(ui(i)) * pi(i)
            Next

            Kb = sumpi / sumeuipi

            If Math.Abs(B) > 1.0E-30 Then
                T = 1 / T_ + (Log(Kb) - A) / B
            Else
                T = 1 / T_
            End If
            If Math.Abs(T) > 1.0E-30 Then T = 1 / T Else T = 1.0E+30
            If T < 10.0 Then T = 10.0
            If T > 10000.0 Then T = 10000.0
            If Double.IsNaN(T) Then T = 1 / T_

            For i = 0 To n
                Vx(i) = pi(i) / sumpi
                Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
            Next

            L = (1 - R) * sumpi
            V = 1 - L

            DSv = C + D * (T - T0)
            DSl = E + F * (T - T0)

            Svid = proppack.RET_Sid(298.15, T, Pf, Vy) * proppack.AUX_MMM(Vy)
            Slid = proppack.RET_Sid(298.15, T, Pf, Vx) * proppack.AUX_MMM(Vx)

            Dim eberror As Double = Sf - L * (DSl + Slid) - V * (DSv + Svid)
            If Not proppack.CurrentMaterialStream.Flowsheet Is Nothing Then proppack.CurrentMaterialStream.Flowsheet.CheckStatus()

            Return eberror ^ 2

        End Function

        Private Function EntropyBalanceSPL(ByVal T As Double, ByVal otherargs As Object) As Double

            If Not proppack.CurrentMaterialStream.Flowsheet Is Nothing Then proppack.CurrentMaterialStream.Flowsheet.CheckStatus()

            Dim SL, balerror As Double

            SL = proppack.DW_CalcEntropy(fi, T, Pf, PropertyPackages.State.Liquid) * proppack.AUX_MMM(fi)

            balerror = Sf - SL

            WriteDebugInfo("PS Flash [IO]: Iteration #" & ecount & ", T = " & T)
            WriteDebugInfo("PS Flash [IO]: Iteration #" & ecount & ", VF = 0 (SP)")
            WriteDebugInfo("PS Flash [IO]: Iteration #" & ecount & ", S error = " & balerror)

            Return balerror


        End Function

        Private Function EntropyBalanceSPV(ByVal T As Double, ByVal otherargs As Object) As Double

            If Not proppack.CurrentMaterialStream.Flowsheet Is Nothing Then proppack.CurrentMaterialStream.Flowsheet.CheckStatus()

            Dim SV, balerror As Double

            SV = proppack.DW_CalcEntropy(fi, T, Pf, PropertyPackages.State.Vapor) * proppack.AUX_MMM(fi)

            balerror = Sf - SV

            WriteDebugInfo("PS Flash [IO]: Iteration #" & ecount & ", T = " & T)
            WriteDebugInfo("PS Flash [IO]: Iteration #" & ecount & ", VF = 1 (SP)")
            WriteDebugInfo("PS Flash [IO]: Iteration #" & ecount & ", S error = " & balerror)

            Return balerror

        End Function

        Private Function CalcKbj1(ByVal K() As Double) As Double

            Return RefK(K(CalcKbj1Index(K)))

        End Function

        ''' <summary>
        ''' Index of the compound whose K value is closest to 1, the reference of the Kb model.
        ''' </summary>
        Private Function CalcKbj1Index(ByVal K() As Double) As Integer

            Dim i As Integer
            Dim n As Integer = UBound(K)

            Dim j As Integer
            Dim first As Integer = 0

            'the reference comes from a compound in the mixture: one at z = 0 has a K value but no
            'part in the equilibrium
            If fi IsNot Nothing AndAlso fi.Length = K.Length Then
                Do While first < n AndAlso fi(first) = 0.0
                    first += 1
                Loop
            End If

            j = first
            For i = first + 1 To n
                If fi IsNot Nothing AndAlso fi.Length = K.Length AndAlso fi(i) = 0.0 Then Continue For
                If Abs(K(i) - 1) < Abs(K(j) - 1) Then j = i
            Next

            Return j

        End Function

        ''' <summary>Reference K value, guarded against zero or negative values (they would break the logarithms).</summary>
        Private Shared Function RefK(ByVal K As Double) As Double

            If K <= 0.0 Then Return 1.0E-20
            Return K

        End Function

        Private Function CalcKbj2(ByVal K() As Double, ByVal K2() As Double, ByVal T1 As Double, ByVal T2 As Double) As Double

            Dim i, j As Integer
            Dim n As Integer = UBound(K)

            Dim Kbj1 As Double
            Dim Kw11(n), Kw21(n) As Double
            Dim wi(n), ti(n), sumti As Double

            For i = 0 To n
                Kw11(i) = K(i)
                Kw21(i) = K2(i)
            Next

            Dim invTdiff As Double = 1 / T2 - 1 / T1
            If Math.Abs(invTdiff) < 1.0E-30 Then invTdiff = 1.0E-30

            sumti = 0
            For i = 0 To n
                If Kw11(i) > 0 AndAlso Kw21(i) > 0 Then
                    ti(i) = Vy(i) * (Log(Kw21(i)) - Log(Kw11(i))) / invTdiff
                End If
                sumti += ti(i)
            Next

            If Math.Abs(sumti) < 1.0E-30 Then
                ' Fallback to CalcKbj1 if weights cannot be computed
                Return CalcKbj1(K)
            End If

            For i = 0 To n
                wi(i) = ti(i) / sumti
            Next

            ' Compute weighted geometric mean: Kbj1 = Exp(sum(wi * log(Ki)))
            Dim logKb As Double = 0
            For i = 0 To n
                If K(i) > 0 Then
                    logKb += wi(i) * Log(K(i))
                End If
            Next

            Kbj1 = Exp(logKb)

            ' Fallback if result is invalid
            If Double.IsNaN(Kbj1) OrElse Kbj1 <= 0 Then
                Kbj1 = K(0)
                For j = 1 To n
                    If Abs(K(j) - 1) < Abs(Kbj1 - 1) Then Kbj1 = K(j)
                Next
            End If

            If Kbj1 <= 0.0 Then Kbj1 = 1.0E-20

            Return Kbj1

        End Function

        Private Function TPErrorFunc(ByVal Rt As Double) As Double

            Dim i As Integer

            For i = 0 To n
                pi(i) = fi(i) / (1 - Rt + Kb0 * Rt * Exp(ui(i)))
            Next

            Dim sumpi As Double = 0
            Dim sumeuipi As Double = 0

            For i = 0 To n
                sumpi += pi(i)
                sumeuipi += Exp(ui(i)) * pi(i)
            Next

            For i = 0 To n
                Vx(i) = pi(i) / sumpi
                Vy(i) = Exp(ui(i)) * pi(i) / sumeuipi
            Next

            L = (1 - Rt) * sumpi
            V = 1 - L

            Dim eberror As Double = sumpi / sumeuipi - 1

            If Not proppack.CurrentMaterialStream.Flowsheet Is Nothing Then proppack.CurrentMaterialStream.Flowsheet.CheckStatus()

            Return eberror ^ 2

        End Function

        Private Function MinimizeError(ByVal alpha As Double) As Double

            Dim n As Integer = UBound(tmpdx)
            Dim i As Integer
            Dim errors(n) As Double

            For i = 0 To n
                errors(i) = (refx(i) - (currx(i) + alpha * tmpdx(i))) ^ 2
            Next

            Return errors.Sum()

        End Function

        Public Overrides ReadOnly Property MobileCompatible As Boolean
            Get
                Return False
            End Get
        End Property
    End Class

End Namespace
