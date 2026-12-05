'    DWSIM Nested Loops Flash Algorithms
'    Copyright 2010-2026 Daniel Wagner O. de Medeiros, Gregor Reichert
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

Imports System.Globalization
Imports System.Math
Imports DWSIM.MathOps.MathEx
Imports DWSIM.MathOps.MathEx.BrentOpt
Imports DWSIM.SharedClasses
Imports IronPython.Runtime.Operations
Imports MathNet.Numerics
Imports System.Linq
Imports DWSIM.ExtensionMethods
Imports DWSIM.Localization

Namespace PropertyPackages.Auxiliary.FlashAlgorithms

    ''' <summary>
    ''' The Flash algorithms in this class are based on the Nested Loops approach to solve equilibrium calculations.
    ''' </summary>
    ''' <remarks></remarks>
    <System.Serializable()> Public Class NestedLoops

        Inherits FlashAlgorithm

        Protected etol As Double = 0.000001
        Protected itol As Double = 0.000001
        Protected maxit_i As Integer = 100
        Protected maxit_e As Integer = 100
        Protected dampingfactor As Double = 1.0
        Dim Hv0, Hvid, Hlid, Hf, Hv, Hl As Double
        Dim Sv0, Svid, Slid, Sf, Sv, Sl As Double

        Protected CalculatingAzeotrope As Boolean = False

        Public DisableParallelCalcs As Boolean = False

        Public Overrides ReadOnly Property MobileCompatible As Boolean
            Get
                Return True
            End Get
        End Property

        Public Property CalledFromSLE As Boolean = False

        Public Property LimitVaporFraction As Boolean = True

        'Upper bound on the vapour fraction for the current flash. It is 1.0 for an ordinary mixture and
        '1 - sum(non-volatile mole fractions) when the feed carries a non-volatile compound (e.g. a polymer),
        'which cannot enter the vapour. Set per call in Flash_PT_1.
        Public Property MaxVaporFraction As Double = 1.0

        Public PTFlashFunction As Func(Of Double(), Double, Double, PropertyPackages.PropertyPackage, Boolean, Double(), Object)

        Sub New()
            MyBase.New()
            Order = 1
        End Sub

        Public Overrides ReadOnly Property AlgoType As Interfaces.Enums.FlashMethod
            Get
                Return Interfaces.Enums.FlashMethod.Nested_Loops_VLE
            End Get
        End Property

        Public Overrides ReadOnly Property Description As String
            Get
                If GlobalSettings.Settings.CurrentCulture = "pt-BR" Then
                    Return "Algoritmo Flash para equil�brio L�quido-Vapor, baseado na equa��o de Rachford e Rice."
                Else
                    Return "Flash Algorithm for Vapor-Liquid Equilibria based on the Rachford-Rice VLE equations."
                End If
            End Get
        End Property

        Public Overrides ReadOnly Property Name As String
            Get
                Return "Nested Loops (VLE)"
            End Get
        End Property

        Public Overrides Function Flash_PT(ByVal Vz As Double(), ByVal P As Double, ByVal T As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim result As Object()

            Dim estimate As Interfaces.IConvergenceHelperResponse = Nothing

            If Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates Or
                    Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions Then
                estimate = DWSIM.SharedClasses.AI.ConvergenceAssistant.SolutionProvider?.GetSolutionEstimate(
                       New DWSIM.AI.ConvergenceAssistant.Classes.ConvergenceHelperRequest With {
                           .CompoundNames = PP.RET_VNAMES(),
                           .NumberOfCompounds = Vz.Count,
                           .MixtureMolarFlows = Vz,
                           .ModelName = PP.ComponentName,
                           .Pressure = P,
                           .Temperature = T,
                           .RequestType = Interfaces.ConvergenceHelperRequestType.PTFlash
                       })
            End If

            Dim calcex As Exception

            Try

                If estimate IsNot Nothing And (Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates Or
                    Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions) Then

                    result = Flash_PT_1(Vz, P, T, PP, ReuseKI, PrevKi, estimate.VaporMolarFlows.Sum())

                Else

                    result = Flash_PT_1(Vz, P, T, PP, ReuseKI, PrevKi)

                End If

                Return result

            Catch ex As Exception

                calcex = ex

            End Try

            If Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_2Pass Or
                        Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions_2Pass Then

                estimate = DWSIM.SharedClasses.AI.ConvergenceAssistant.SolutionProvider?.GetSolutionEstimate(
                       New DWSIM.AI.ConvergenceAssistant.Classes.ConvergenceHelperRequest With {
                           .CompoundNames = PP.RET_VNAMES(),
                           .NumberOfCompounds = Vz.Count,
                           .MixtureMolarFlows = Vz,
                           .ModelName = PP.ComponentName,
                           .Pressure = P,
                           .Temperature = T,
                           .RequestType = Interfaces.ConvergenceHelperRequestType.PTFlash
                       })

                If estimate IsNot Nothing Then

                    Try

                        result = Flash_PT_1(Vz, P, T, PP, ReuseKI, PrevKi, estimate.VaporMolarFlows.Sum())

                    Catch ex As Exception

                        If Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions Or
                        Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Solutions Then

                            If estimate IsNot Nothing Then

                                Return New Object() {estimate.Liquid1MolarFlows.Sum,
                            estimate.VaporMolarFlows.Sum,
                            estimate.Liquid1MolarFlows.NormalizeY(),
                            estimate.VaporMolarFlows.NormalizeY(),
                            0, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector, estimate.KValuesVL1}

                            Else

                                Throw New Exception(L10n.T("{0}: Unable to calculate PT Flash with P = {1} and T = {2}, molar fractions = {3}", PP.ComponentName, P, T, Vz.ToArrayString(PP.RET_VNAMES(), "G3")))

                            End If

                        End If

                    End Try

                Else

                    Throw calcex

                End If

            Else

                Throw calcex

            End If

            Return Nothing

        End Function

        Public Function Flash_PT_1(ByVal Vz As Double(), ByVal P As Double, ByVal T As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing, Optional ByVal Vest As Double = -1) As Object

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PT", Name & " (PT Flash)", "Pressure-Temperature Flash Algorithm Routine", True)

            IObj?.Paragraphs.Add("This routine tries to find the compositions of a liquid and a vapor phase at equilibrium by solving the Rachford-Rice equation using a newton convergence approach.")

            IObj?.Paragraphs.Add("The Rachford-Rice equation is")

            IObj?.Paragraphs.Add("<math>\sum_i\frac{z_i \, (K_i - 1)}{1 + \beta \, (K_i - 1)}= 0</math>")

            IObj?.Paragraphs.Add("where:")

            IObj?.Paragraphs.Add("<math_inline>z_{i}</math_inline> is the mole fraction of component i in the feed liquid (assumed to be known);")
            IObj?.Paragraphs.Add("<math_inline>\beta</math_inline> is the fraction of feed that is vaporised;")
            IObj?.Paragraphs.Add("<math_inline>K_{i}</math_inline> is the equilibrium constant of component i.")

            IObj?.Paragraphs.Add("The equilibrium constants K<sub>i</sub> are in general functions of many parameters, though the most important is arguably temperature; they are defined as:")

            IObj?.Paragraphs.Add("<math>y_i = K_i \, x_i</math>")

            IObj?.Paragraphs.Add("where:")

            IObj?.Paragraphs.Add("<math_inline>x_i</math_inline> is the mole fraction of component i in liquid phase;")
            IObj?.Paragraphs.Add("<math_inline>y_i</math_inline> is the mole fraction of component i in gas phase.")

            IObj?.Paragraphs.Add("Once the Rachford-Rice equation has been solved for <math_inline>\beta</math_inline>, the compositions x<sub>i</sub> and y<sub>i</sub> can be immediately calculated as:")

            IObj?.Paragraphs.Add("<math>x_i =\frac{z_i}{1+\beta(K_i-1)}\\y_i=K_i\,x_i</math>")

            IObj?.Paragraphs.Add("The Rachford - Rice equation can have multiple solutions for <math_inline>\beta</math_inline>, at most one of which guarantees that all <math_inline>x_i</math_inline> and <math_inline>y_i</math_inline> will be positive. In particular, if there is only one <math_inline>\beta</math_inline> for which:")
            IObj?.Paragraphs.Add("<math>\frac{1}{1-K_\text{max}}=\beta_\text{min}<\beta<\beta_\text{max}=\frac{1}{1-K_\text{min}}</math>")
            IObj?.Paragraphs.Add("then that <math_inline>\beta</math_inline> is the solution; if there are multiple  such <math_inline>\beta</math_inline>s, it means that either <math_inline>K_{max}<1</math_inline> or <math_inline>K_{min}>1</math_inline>, indicating respectively that no gas phase can be sustained (and therefore <math_inline>\beta=0</math_inline>) or conversely that no liquid phase can exist (and therefore <math_inline>\beta=1</math_inline>).")

            IObj?.Paragraphs.Add("DWSIM initializes the current calculation with ideal K-values estimated from vapor pressure data for each compound, or by using previously calculated values from an earlier solution.")

            Dim i, n, ecount As Integer
            Dim Pb, Pd, Pmin, Pmax, Px As Double
            Dim d1, d2 As Date, dt As TimeSpan
            Dim L, V, F As Double

            d1 = Date.Now

            etol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_External_Loop_Tolerance).ToDoubleFromInvariant()
            maxit_e = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_External_Iterations)
            itol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Internal_Loop_Tolerance).ToDoubleFromInvariant()
            maxit_i = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_Internal_Iterations)
            dampingfactor = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_DampingFactor).ToDoubleFromInvariant()

            n = Vz.Length - 1

            Dim Vn(n) As String, Vx(n), Vy(n), Vx_ant(n), Vy_ant(n), Vp(n), Ki(n), Ki_ant(n), fi(n) As Double
            Dim Vx0(n), Vy0(n), Ki0(n) As Double
            Dim VPc(n), VTc(n), Vw(n) As Double

            VPc = PP.RET_VPC()
            VTc = PP.RET_VTC()
            Vw = PP.RET_VW()
            Vn = PP.RET_VNAMES()

            Array.Copy(Vz, fi, n + 1)

            'Calculate Ki`s

            Vp = PP.RET_VPVAP(T)

            ' Non-volatile components (e.g. a polymer) stay in the liquid. The single-component shortcut
            ' below keys off the largest mole fraction, which for a polymer solution is the solvent (a
            ' polymer has a tiny mole fraction), so it would collapse the flash to a pure-solvent bubble/dew
            ' and never form the solvent-vapour + polymer-liquid split. Skip that shortcut when present.
            Dim nonvol = PP.RET_VNONVOLATILE()
            Dim hasNonVol As Boolean = False
            Dim sumnonvol As Double = 0.0
            For i = 0 To n
                If nonvol(i) Then
                    hasNonVol = True
                    sumnonvol += Vz(i)
                End If
            Next
            ' The vapour cannot hold the non-volatiles, so the largest possible vapour fraction is the
            ' one that puts every volatile in the vapour: Vmax = 1 - sum(non-volatile mole fractions).
            ' Without this cap the Newton step overshoots to V = 1, where the whole feed (polymer included)
            ' is reported as vapour and the liquid product vanishes.
            Dim VmaxCap As Double = 1.0
            If hasNonVol Then VmaxCap = 1.0 - sumnonvol
            MaxVaporFraction = VmaxCap

            'a compound present whose vapour pressure is below 1e-10 P without being flagged non-volatile (an
            'ionic liquid near ambient temperature: its model-fluid vapour pressure is 1e-15 to 1e-6 Pa at 298 K).
            'The single-root stability test, the K check of the split and the phase-label check below apply only
            'to such feeds
            Dim nearNonVol As Boolean = False
            For i = 0 To n
                If Vz(i) > 0.0# AndAlso Vp(i) > 0.0# AndAlso Vp(i) < 0.0000000001 * P Then nearNonVol = True
            Next

            If Not ReuseKI Then
                Ki = Vp.MultiplyConstY(1 / P)
                For i = 0 To n
                    If Double.IsNaN(Ki(i)) Or Double.IsInfinity(Ki(i)) Then Ki(i) = 1.0E+20
                    If Ki(i) = 0.0 Then Ki(i) = 1.0E-20
                Next
            Else
                For i = 0 To n
                    Ki(i) = PrevKi(i)
                    If Double.IsNaN(Ki(i)) Or Double.IsInfinity(Ki(i)) Then Ki(i) = 1.0E+20
                    If Ki(i) = 0.0 Then Ki(i) = 1.0E-20
                Next
            End If

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))

            IObj?.Paragraphs.Add(String.Format("Temperature: {0} K", T))
            IObj?.Paragraphs.Add(String.Format("Pressure: {0} Pa", P))
            IObj?.Paragraphs.Add(String.Format("Compounds: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Initial estimates for K: {0}", Ki.ToMathArrayString))

            'Estimate V

            If T > MathEx.Common.Max(VTc, Vz) And Not hasNonVol Then
                Vy = Vz
                Vx = Vy.DivideY(Ki).NormalizeY
                Vx = Vx.ReplaceInvalidsWithZeroes()
                V = 1
                L = 0
                d2 = Date.Now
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

            If Abs(Pb - Pd) / Pb < 0.0000001 And Vz.Max > 0.99 And Not hasNonVol Then
                'one comp only
                Px = Vp.MultiplyY(Vz).Sum
                d2 = Date.Now
                If Px <= P Then
                    L = 1
                    V = 0
                    Vx = Vz
                    Vy = Vx.MultiplyY(Ki).NormalizeY()
                    Vy = Vy.ReplaceInvalidsWithZeroes()
                    GoTo out
                Else
                    L = 0
                    V = 1
                    Vy = Vz
                    Vx = Vy.DivideY(Ki).NormalizeY()
                    Vx = Vx.ReplaceInvalidsWithZeroes()
                    GoTo out
                End If
            End If

            ' the all-liquid and all-vapour tests look at the compounds present only: a compound at zero
            ' fraction with a tiny or a huge vapour pressure would switch them off
            Dim vpPresent = Enumerable.Range(0, n + 1).Where(Function(q) Vz(q) <> 0.0#).Select(Function(q) Vp(q)).ToArray()
            If vpPresent.Length = 0 Then vpPresent = Vp
            Dim vpMaxP = vpPresent.Max, vpMinP = vpPresent.Min

            'Raoult's law puts every bubble pressure below the largest vapour pressure, but with activity
            'coefficients above one the liquid can boil with every vapour pressure below P (water/1-butanol at
            '1 atm, 366-372 K): for an activity-coefficient package the shortcut also needs the feed's own
            'bubble pressure, sum(z K(z)) P, to be below P
            Dim allLiquid As Boolean = vpMaxP < P And vpMinP > 0
            Dim allLiquidOneRoot As Boolean = False
            If allLiquid AndAlso PP.PackageType = PropertyPackages.PackageType.ActivityCoefficient Then
                allLiquid = PP.DW_CalcKvalue(Vz, Vz, T, P).MultiplyY(Vz).SumY < 1.0
            ElseIf allLiquid AndAlso PP.PackageType = PropertyPackages.PackageType.EOS Then
                'an equation of state can have the vapour root of the feed below its liquid root in Gibbs energy
                'while every vapour pressure is below P (water/benzene/toluene 0.5/0.25/0.25 at 5 bar from 401.5 K;
                'benzene's vapour pressure reaches 5 bar only at 416 K, and the feed is all vapour from 412 K)
                Dim lnzl = PP.DW_CalcLnFugCoeff(Vz, T, P, State.Liquid)
                Dim lnzv = PP.DW_CalcLnFugCoeff(Vz, T, P, State.Vapor)
                Dim dglv As Double = 0.0
                For i = 0 To n
                    If Vz(i) > 0.0# Then dglv += Vz(i) * (lnzl(i) - lnzv(i))
                Next
                allLiquid = dglv <= 0.0#
                'dglv is exactly zero when the feed has a single density root, and then it says nothing
                allLiquidOneRoot = dglv = 0.0#
            End If

            If allLiquid Then

                'all liquid
                L = 1
                V = 0
                Vx = Vz
                Vy = Vx.MultiplyY(Ki).NormalizeY()
                Vy = Vy.ReplaceInvalidsWithZeroes()

                'a single-root feed with an effectively non-volatile compound (nearNonVol) is tested for
                'stability before it is reported as one liquid: CO2 + an ionic liquid at 313 K and 90 bar, above the
                'extrapolated CO2 vapour pressure (89.9 bar), splits into a CO2-rich phase and the ionic-liquid-rich
                'liquid. A stable feed (or a failed test), and every other feed, stays as above.
                If allLiquidOneRoot AndAlso nearNonVol AndAlso Not hasNonVol Then
                    Dim chk1 As Object() = Nothing
                    Try
                        chk1 = PTStabilityCheck(Vz, P, T, PP, 0.0#, Vx, Vy, Enumerable.Repeat(1.0#, n + 1).ToArray())
                    Catch ex As Exception
                        chk1 = Nothing
                    End Try
                    If chk1 IsNot Nothing Then
                        V = chk1(0)
                        L = 1.0# - V
                        Vx = chk1(1)
                        Vy = chk1(2)
                        Ki = chk1(3)
                        GoTo labels
                    End If
                End If

                GoTo out

            ElseIf vpMinP > P And vpMinP > 0 AndAlso Not (PP.PackageType = PropertyPackages.PackageType.EOS AndAlso vpMinP < 2.0# * P AndAlso EOSDewSum(Vz, Ki, T, P, PP) > 1.0#) Then

                'all vapor. With an equation of state the vapour pressures above come from the compound
                'correlation, and the dew point of the model can lie above the temperature where every one
                'of them exceeds P (water with a user vapour pressure fit 13 % high at 373 K, 5 % oxygen,
                'Peng-Robinson, 1 atm: all vapour by the correlation from 369.5 K, dew point 373.0 K). Within
                'a factor of 2 of P the shortcut stands only when the incipient liquid of the model says so,
                'sum(z/K) <= 1 (the tangent plane test with a liquid trial phase).
                L = 0
                V = 1
                Vy = Vz
                Vx = Vy.DivideY(Ki).NormalizeY()
                Vx = Vx.ReplaceInvalidsWithZeroes()
                GoTo out

            End If

            Dim Vmin, Vmax, g As Double
            Vmin = 1.0#
            Vmax = 0.0#
            For i = 0 To n
                ' an absent compound (z = 0) bounds nothing: its terms -1/(K-1) and 1/(1-K) only widen the bracket
                If Vz(i) = 0.0# Then Continue For
                If (Ki(i) * Vz(i) - 1) / (Ki(i) - 1) < Vmin Then Vmin = (Ki(i) * Vz(i) - 1) / (Ki(i) - 1)
                If (1 - Vz(i)) / (1 - Ki(i)) > Vmax Then Vmax = (1 - Vz(i)) / (1 - Ki(i))
            Next

            If Vmin < 0.0# Then Vmin = 0.0#
            If Vmin = 1.0# Then Vmin = 0.0#
            If Vmax = 0.0# Then Vmax = 1.0#
            If Vmax > 1.0# Then Vmax = 1.0#
            If Vmax > VmaxCap Then Vmax = VmaxCap

            If Vest >= 0 Then
                V = Vest
            Else
                V = (Vmin + Vmax) / 2
            End If

            g = 0.0#
            For i = 0 To n
                g += Vz(i) * (Ki(i) - 1) / (V + (1 - V) * Ki(i))
            Next

            If g > 0 Then Vmin = V Else Vmax = V

            V = Brent.BrentOpt3(Vmin, Vmax, 10, 0.001, 100,
                           Function(Vb)
                               Return ZeroAbsentNaN(Vz.MultiplyY(Ki.AddConstY(-1).DivideY(Ki.AddConstY(-1).MultiplyConstY(Vb).AddConstY(1))), Vz).SumY
                           End Function)

            If V > 1.0 Or V < 0.0 Then V = Vmin + (Vmax - Vmin) / 2

            L = 1 - V

            IObj?.Paragraphs.Add(String.Format("Initial estimate for V: {0}", V))
            IObj?.Paragraphs.Add(String.Format("Initial estimate for L (1-V): {0}", L))

            If n = 0 Then
                If Vp(0) <= P Then
                    V = 0.0#
                Else
                    V = 1.0#
                End If
            End If

            Vy = ZeroAbsentNaN(Vz.MultiplyY(Ki).DivideY(Ki.AddConstY(-1).MultiplyConstY(V).AddConstY(1)), Vz).NormalizeY
            Vx = Vy.DivideY(Ki).NormalizeY

            Array.Copy(Ki, Ki0, n + 1)
            Array.Copy(Vx, Vx0, n + 1)
            Array.Copy(Vy, Vy0, n + 1)

            Dim r1 As Object()

            'Return New Object() {V, Vx, Vy, Ki, F, ecount, overshoot}

            r1 = ConvergeVF(IObj, V, Vz, Vx0, Vy0, Ki0, P, T, PP, 0)

            Dim failed = False


            If r1(6) = True And Math.Abs(Vmax - Vmin) > 0.01 Then
                Try
                    r1 = ConvergeVF(IObj, V, Vz, Vx0, Vy0, Ki0, P, T, PP, 1.0)
                Catch ex As Exception
                    failed = True
                End Try
            End If

            If r1(6) = True And Math.Abs(Vmax - Vmin) > 0.01 Or failed Then
                r1 = ConvergeVF(IObj, V, Vz, r1(1), r1(2), r1(3), P, T, PP, 1.0)
            End If

            V = r1(0)
            L = 1 - V
            Vx = r1(1)
            Vy = r1(2)
            Ki = r1(3)
            F = r1(4)
            ecount = r1(5)

            'ConvergeVF stops on the Rachford-Rice residual, which can be met with the K values still moving: with
            'an effectively non-volatile compound it is met after one or two iterations (CO2 + [omim][Tf2N],
            '324 K, 38 bar: x(CO2) = 0.612 against 0.583 at equilibrium, ln K still 0.064 off). A split whose K
            'values are more than 1 % off the ones of its own phase compositions, in a feed with an effectively
            'non-volatile compound (nearNonVol), is finished by the damped successive substitution; any other split
            'stands as it came.
            If V > 0.0# AndAlso V < 1.0# AndAlso nearNonVol AndAlso Not hasNonVol Then
                Dim Kchk = PP.DW_CalcKvalue(Vx, Vy, T, P)
                Dim dkchk As Double = 0.0
                For i = 0 To n
                    If Vz(i) > 0.0# AndAlso Ki(i) > 0.0# AndAlso Kchk(i) > 0.0# Then dkchk = Math.Max(dkchk, Math.Abs(Log(Kchk(i) / Ki(i))))
                Next
                If dkchk > 0.01 Then
                    Dim rk As Object() = Nothing
                    Try
                        rk = ConvergeVFDamped(Vz, Ki, P, T, PP)
                    Catch exk As Exception
                        rk = Nothing
                    End Try
                    If rk IsNot Nothing Then
                        V = rk(0)
                        L = 1 - V
                        Vx = rk(1)
                        Vy = rk(2)
                        Ki = rk(3)
                        F = rk(4)
                        ecount = rk(5)
                    End If
                End If
            End If

            If V <= 0.0# Then
                V = 0.0#
                L = 1.0#
                Vx = Vz
                Vy = Ki.MultiplyY(Vx).NormalizeY
            End If
            If V >= 1.0# Then
                V = 1.0#
                L = 0.0#
                Vy = Vz
                Vx = Vy.DivideY(Ki).NormalizeY
            End If
            If PP.AUX_CheckTrivial(Ki, 0.1, Vz) And L > 0.0 And V > 0.0 Then
                Dim gl = PP.DW_CalcGibbsEnergy(Vx, T, P, "L")
                Dim gv = PP.DW_CalcGibbsEnergy(Vy, T, P, "V")
                If Math.Abs(gl / gv - 1.0) < 0.01 Then
                    Dim zl = PP.AUX_Z(Vx, T, P, Interfaces.Enums.PhaseName.Liquid)
                    Dim zv = PP.AUX_Z(Vy, T, P, Interfaces.Enums.PhaseName.Vapor)
                    Dim zc = PP.RET_VZC().MultiplyY(Vz).Sum
                    Dim vapour As Boolean = zl > zc And zv > zc
                    'Z of the feed has a minimum along a near-critical isotherm, so against the critical Z it gave
                    'the same one-root fluid both labels (CO2/N2 0.94/0.06, 298 K: liquid at 98 bar, vapour at
                    '100-122 and 138-140 bar, liquid at 124-136 bar from the overshoot of the loop)
                    If PP.PackageType = PropertyPackages.PackageType.EOS Then
                        Dim zfl = PP.AUX_Z(Vz, T, P, Interfaces.Enums.PhaseName.Liquid)
                        Dim zfv = PP.AUX_Z(Vz, T, P, Interfaces.Enums.PhaseName.Vapor)
                        If Math.Abs(zfl - zfv) <= 0.0000000001 * Math.Abs(zfv) Then vapour = Not PTSingleIsLiquid(Vz, T, P, PP)
                    End If
                    If vapour Then
                        V = 1.0#
                        L = 0.0#
                        Vy = Vz
                        Vx = Vy.DivideY(Ki).NormalizeY
                    Else
                        V = 0.0#
                        L = 1.0#
                        Vx = Vz
                        Vy = Ki.MultiplyY(Vx).NormalizeY
                    End If
                End If
            End If

            'a split that raises the Gibbs energy of the feed, and a single phase reached on K values near
            'unity, are checked against the stability of the feed (a failure of the check keeps the result)
            If PP.PackageType = PropertyPackages.PackageType.EOS AndAlso Not hasNonVol Then
                Dim chk As Object() = Nothing
                Try
                    chk = PTStabilityCheck(Vz, P, T, PP, V, Vx, Vy, Ki)
                Catch ex As Exception
                    chk = Nothing
                End Try
                If chk IsNot Nothing Then
                    V = chk(0)
                    L = 1.0# - V
                    Vx = chk(1)
                    Vy = chk(2)
                    Ki = chk(3)
                End If
            End If

labels:     'two dense phases with a single root each can converge either way round (CO2 + an ionic liquid,
            '313 K, 88 bar: pure CO2 as the "liquid", the ionic-liquid-rich phase as the "vapour", V = 0.997).
            'When the vapour holds more of the least volatile compound than the liquid, and it is also the denser
            'phase (mass density, each phase on its root of lower Gibbs energy), the labels are swapped.
            If V > 0.0# AndAlso V < 1.0# AndAlso nearNonVol Then
                Dim ih As Integer = -1
                For i = 0 To n
                    If Vz(i) > 0.0# AndAlso (ih < 0 OrElse Vp(i) < Vp(ih)) Then ih = i
                Next
                If ih >= 0 AndAlso Vy(ih) > Vx(ih) Then
                    Dim mw = PP.RET_VMM()
                    'mass density over P / (R T): MW / Z on the root of lower Gibbs energy
                    Dim rhoOf = Function(w As Double()) As Double
                                    Dim ll = PP.DW_CalcLnFugCoeff(w, T, P, State.Liquid)
                                    Dim lv = PP.DW_CalcLnFugCoeff(w, T, P, State.Vapor)
                                    Dim gl As Double = 0.0, gv As Double = 0.0
                                    For j = 0 To n
                                        If w(j) > 0.0 Then
                                            gl += w(j) * (Log(w(j)) + ll(j))
                                            gv += w(j) * (Log(w(j)) + lv(j))
                                        End If
                                    Next
                                    Dim zz As Double = If(gl <= gv, PP.AUX_Z(w, T, P, Interfaces.Enums.PhaseName.Liquid), PP.AUX_Z(w, T, P, Interfaces.Enums.PhaseName.Vapor))
                                    Return w.MultiplyY(mw).SumY / zz
                                End Function
                    If rhoOf(Vy) > rhoOf(Vx) Then
                        Dim tmp As Double() = Vx
                        Vx = Vy
                        Vy = tmp
                        V = 1.0# - V
                        L = 1.0# - V
                        For i = 0 To n
                            If Ki(i) <> 0.0# Then Ki(i) = 1.0# / Ki(i)
                        Next
                    End If
                End If
            End If

            d2 = Date.Now

            dt = d2 - d1

out:        WriteDebugInfo("PT Flash [NL]: Converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms. Error function value: " & F)

            IObj?.Paragraphs.Add("The algorithm converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms. Error function value: " & F)

            IObj?.Paragraphs.Add(String.Format("Final converged values for K: {0}", Ki.ToMathArrayString))

            IObj?.Close()

            If SharedClasses.AI.ConvergenceAssistant.Manager IsNot Nothing Then
                SharedClasses.AI.ConvergenceAssistant.Manager?.StoreData(
                        New AI.ConvergenceAssistant.Classes.ConvergenceHelperTrainingData With {
                        .CompoundNames = PP.RET_VNAMES(), .ModelName = PP.ComponentName, .NumberOfCompounds = Ki.Count,
                        .Temperature = T.ToString("F4", CultureInfo.InvariantCulture),
                        .Pressure = P.ToString("F4", CultureInfo.InvariantCulture),
                        .VaporMolarFraction = V.ToString("F4", CultureInfo.InvariantCulture),
                        .Liquid1MolarFlows = Vx.MultiplyConstY(L).ToString("F4"),
                        .VaporMolarFlows = Vy.MultiplyConstY(V).ToString("F4"),
                        .KValuesVL1 = Ki.ToString("F4"),
                        .MixtureMolarFlows = Vz.ToString("F4"),
                        .RequestType = Interfaces.ConvergenceHelperRequestType.PTFlash})
            End If

            'Reject a trivial two-phase result: when successive substitution stalls with every K-value
            'at unity the two "phases" are the feed itself, reported as a spurious split. Collapse it to
            'the single phase the feed actually is, told apart by its compressibility factor.
            If V > 0.000001 AndAlso V < 0.999999 Then
                Dim maxlnk As Double = 0.0
                For itk As Integer = 0 To n
                    If Vx(itk) > 1.0E-20 AndAlso Vy(itk) > 1.0E-20 Then maxlnk = Math.Max(maxlnk, Math.Abs(Math.Log(Vy(itk) / Vx(itk))))
                Next
                If maxlnk < 0.0001 Then
                    Dim zfeed = PP.AUX_Z(Vz, T, P, Interfaces.Enums.PhaseName.Liquid)
                    If zfeed > 0.3 Then
                        V = 1.0 : L = 0.0
                    Else
                        V = 0.0 : L = 1.0
                    End If
                    Vx = DirectCast(Vz.Clone(), Double())
                    Vy = DirectCast(Vz.Clone(), Double())
                    WriteDebugInfo("PT Flash [NL]: trivial (K~1) split rejected; reported as single phase.")
                End If
            End If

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

        ''' <summary>
        ''' Checks a result of the Rachford-Rice loop of Flash_PT_1 that the loop itself cannot vouch for, against
        ''' the stability of the feed: a two-phase split whose Gibbs energy is above that of the feed as one
        ''' phase, and a single phase reached on K values within 10 % of unity. Returns Nothing when the result
        ''' stands, otherwise {V, Vx, Vy, Ki}.
        ''' </summary>
        ''' <remarks>
        ''' The loop stops when the Rachford-Rice residual, evaluated with the K values just recomputed, is below
        ''' the tolerance; nothing checks that the K values themselves have settled. Near a critical point, and
        ''' anywhere the feed has a single root, K goes to 1 and the residual is small for any split: CO2/N2
        ''' (0.94/0.06, Peng-Robinson, 298 K) stopped at 74 bar after two iterations with V = 0.38 while the feed
        ''' is stable (|d ln f| 0.18), and methane/propane (50/50, 300 K) above its bubble pressure (88 bar) gave
        ''' V = 0.12-0.34. A split above the Gibbs energy of the feed cannot be the equilibrium. The trivial
        ''' solution is reached alike by a stable and by an unstable feed: water/n-hexane/methane (0.5/0.3/0.2,
        ''' 10 bar, 399 K) ended as all vapour on K within 0.03 of 1, while it splits into vapour and water (the
        ''' split is 0.16 below the feed in G/RT).
        ''' The stability test decides. An unstable feed is split again by successive substitution from its most
        ''' negative stationary point, and that split is kept when it lowers the Gibbs energy of the feed.
        ''' Otherwise a single phase stands as it came, and a split becomes one phase: with two roots, the one
        ''' of lower Gibbs energy; with one, the label of PTSingleIsLiquid.
        ''' </remarks>
        Private Function PTStabilityCheck(Vz As Double(), P As Double, T As Double, PP As PropertyPackages.PropertyPackage,
                                          V As Double, Vx As Double(), Vy As Double(), Ki As Double()) As Object()

            Dim n As Integer = Vz.Length - 1

            Dim split As Boolean = V > 0.0# AndAlso V < 1.0#
            'an all-vapour result on K values away from unity is also tested when the feed is below its dew point
            'on those K values: natural gas with 0.44 % water and 55 % nitrogen (Peng-Robinson, 30.65 bar) lost
            'its water-rich liquid below 40 C, where the loop drifted to a hydrocarbon-rich liquid that vanished,
            'and ended as vapour with sum(z/K) = 2.27 at 35 C
            If Not split AndAlso Not PP.AUX_CheckTrivial(Ki, 0.1, Vz) AndAlso
                Not (V >= 1.0# AndAlso EOSDewSum(Vz, Ki, T, P, PP) > 1.0#) Then Return Nothing

            'single compounds, solids and salts are left to the existing code
            If PP.AUX_IS_SINGLECOMP(Vz) Then Return Nothing
            Dim cprops = PP.DW_GetConstantProperties()
            For j = 0 To n
                If Vz(j) > 0.0 AndAlso (cprops(j).IsSolid Or cprops(j).TemperatureOfFusion > 1000.0 Or cprops(j).Normal_Boiling_Point * 0.7 > 1000.0) Then Return Nothing
            Next

            'G/RT of one mole of a phase with the given log fugacity coefficients
            Dim gphase = Function(w As Double(), lnphi As Double()) As Double
                             Dim s As Double = 0.0
                             For j = 0 To n
                                 If w(j) > 0.0 Then s += w(j) * (Log(w(j)) + lnphi(j))
                             Next
                             Return s
                         End Function

            Dim lnzl = PP.DW_CalcLnFugCoeff(Vz, T, P, State.Liquid)
            Dim lnzv = PP.DW_CalcLnFugCoeff(Vz, T, P, State.Vapor)
            Dim gzl As Double = gphase(Vz, lnzl)
            Dim gzv As Double = gphase(Vz, lnzv)
            Dim gfeed As Double = Math.Min(gzl, gzv)

            If split Then
                Dim gsplit As Double = (1.0 - V) * gphase(Vx, PP.DW_CalcLnFugCoeff(Vx, T, P, State.Liquid)) +
                                       V * gphase(Vy, PP.DW_CalcLnFugCoeff(Vy, T, P, State.Vapor))
                If Not gsplit - gfeed > 0.0000000001 Then Return Nothing
            End If

            'log fugacity coefficients on the root of lower Gibbs energy, and the tangent plane of the feed
            Dim lnphimin = Function(w As Double()) As Double()
                               Dim ll = PP.DW_CalcLnFugCoeff(w, T, P, State.Liquid)
                               Dim lv = PP.DW_CalcLnFugCoeff(w, T, P, State.Vapor)
                               Return If(gphase(w, ll) <= gphase(w, lv), ll, lv)
                           End Function
            Dim lnz As Double() = If(gzl <= gzv, lnzl, lnzv)
            Dim tpd = Function(w0 As Double()) As Double
                          Dim w = w0.NormalizeY()
                          Dim lnw = lnphimin(w)
                          Dim s As Double = 0.0
                          For j = 0 To n
                              If Vz(j) > 0.0 AndAlso w(j) > 0.0 Then s += w(j) * (Log(w(j)) + lnw(j) - Log(Vz(j)) - lnz(j))
                          Next
                          Return s
                      End Function

            'the most negative stationary point of the tangent plane distance
            Dim seed As Double() = Nothing
            Dim seedtpd As Double = -0.00000001
            Dim st As Object() = StabTest(T, P, Vz, PP.RET_VTC(), PP)
            If Not st(0) Then
                Dim est As Double(,) = st(1)
                For k = 0 To est.GetLength(0) - 1
                    Dim w As Double() = New Double(n) {}
                    For j = 0 To n
                        w(j) = If(Vz(j) > 0.0, est(k, j), 0.0)
                    Next
                    If w.SumY <= 0.0 Then Continue For
                    w = w.NormalizeY()
                    Dim tw As Double = tpd(w)
                    If tw < seedtpd Then
                        seed = w
                        seedtpd = tw
                    End If
                Next
            End If

            If seed IsNot Nothing Then
                'the new phase is the vapour when it is the less dense of the two (on their roots of lower
                'Gibbs energy); the other assignment is tried when the first one gives no split
                Dim Zof = Function(w As Double()) As Double
                              Dim ll = PP.DW_CalcLnFugCoeff(w, T, P, State.Liquid)
                              Dim lv = PP.DW_CalcLnFugCoeff(w, T, P, State.Vapor)
                              If gphase(w, ll) <= gphase(w, lv) Then
                                  Return PP.AUX_Z(w, T, P, Interfaces.Enums.PhaseName.Liquid)
                              Else
                                  Return PP.AUX_Z(w, T, P, Interfaces.Enums.PhaseName.Vapor)
                              End If
                          End Function
                Dim seedIsVapour As Boolean = Zof(seed) > Zof(Vz)
                For Each asVapour In {seedIsVapour, Not seedIsVapour}
                    Dim K0(n) As Double
                    For j = 0 To n
                        If Vz(j) > 0.0 AndAlso seed(j) > 0.0 Then
                            K0(j) = If(asVapour, seed(j) / Vz(j), Vz(j) / seed(j))
                        Else
                            K0(j) = 1.0
                        End If
                    Next
                    Dim r = PTStabSplit(Vz, P, T, K0, PP)
                    If r IsNot Nothing Then
                        Dim Vn As Double = r(0)
                        Dim xn As Double() = r(1), yn As Double() = r(2)
                        Dim gyv As Double = gphase(yn, PP.DW_CalcLnFugCoeff(yn, T, P, State.Vapor))
                        Dim gn As Double = (1.0 - Vn) * gphase(xn, PP.DW_CalcLnFugCoeff(xn, T, P, State.Liquid)) + Vn * gyv
                        'a vapour whose liquid root has the lower Gibbs energy is a second liquid, which this
                        'vapour-liquid flash cannot represent (ethyl acetate/water, Peng-Robinson, 330 K, 1 atm)
                        If gfeed - gn > 0.0000000001 AndAlso gyv <= gphase(yn, PP.DW_CalcLnFugCoeff(yn, T, P, State.Liquid)) Then Return r
                    End If
                Next
            End If

            'a single phase stands as it came
            If Not split Then Return Nothing

            'a split that does not lower the Gibbs energy of the feed: one phase, on the root of lower Gibbs
            'energy, or with a single root, by PTSingleIsLiquid
            Dim oneroot As Boolean = True
            For j = 0 To n
                If Vz(j) > 0.0 AndAlso Math.Abs(lnzl(j) - lnzv(j)) > 0.0000000001 Then
                    oneroot = False
                    Exit For
                End If
            Next
            Dim liquid As Boolean = If(oneroot, PTSingleIsLiquid(Vz, T, P, PP), gzl <= gzv)

            If liquid Then
                Return New Object() {0.0#, Vz, Ki.MultiplyY(Vz).NormalizeY, Ki}
            Else
                Return New Object() {1.0#, Vz.DivideY(Ki).NormalizeY, Vz, Ki}
            End If

        End Function

        ''' <summary>
        ''' Two-phase split by successive substitution from the K values K0, with the vapour fraction solved
        ''' exactly at each step. Returns {V, Vx, Vy, Ki}, or Nothing when it ends outside the two-phase region.
        ''' </summary>
        ''' <remarks>
        ''' K values seeded from a stationary point of the tangent plane distance put the Rachford-Rice root on
        ''' the edge (the new phase is incipient), so the vapour fraction is held at 0 or 1 until the K values
        ''' move it inside.
        ''' </remarks>
        Private Function PTStabSplit(Vz As Double(), P As Double, T As Double, K0 As Double(), PP As PropertyPackages.PropertyPackage) As Object()

            Dim n As Integer = Vz.Length - 1
            Dim K As Double() = DirectCast(K0.Clone(), Double())
            Dim Vx As Double() = Nothing, Vy As Double() = Nothing
            Dim V As Double = 0.0

            For it As Integer = 1 To maxit_e
                Dim Kc As Double() = K
                Dim rr As Func(Of Double, Double) = Function(vv) ZeroAbsentNaN(Vz.MultiplyY(Kc.AddConstY(-1).DivideY(Kc.AddConstY(-1).MultiplyConstY(vv).AddConstY(1))), Vz).SumY
                If rr(0.0#) <= 0.0# Then
                    V = 0.0#
                ElseIf rr(1.0#) >= 0.0# Then
                    V = 1.0#
                Else
                    V = Brent.BrentOpt3(0.0#, 1.0#, 20, 0.0000000001, 100, rr)
                End If
                Vx = ZeroAbsentNaN(Vz.DivideY(Kc.AddConstY(-1).MultiplyConstY(V).AddConstY(1)), Vz).NormalizeY()
                Vy = Vx.MultiplyY(Kc).NormalizeY()
                Dim Knew = PP.DW_CalcKvalue(Vx, Vy, T, P)
                Dim dk As Double = 0.0
                For j = 0 To n
                    If Vz(j) > 0.0 Then dk = Math.Max(dk, Math.Abs(Log(Knew(j) / Kc(j))))
                Next
                If Double.IsNaN(dk) OrElse Double.IsInfinity(dk) Then Return Nothing
                K = Knew
                If dk < 0.00000001 Then Exit For
            Next

            If V <= 0.0# OrElse V >= 1.0# Then Return Nothing
            Return New Object() {V, Vx, Vy, K}

        End Function

        ''' <summary>
        ''' Dew-point sum, sum(z/K), of the feed as vapour against its incipient liquid on the model's own K
        ''' values, by successive substitution from the K values K0. Above 1 the feed is below its dew point.
        ''' Returns 0 when the substitution reaches the trivial solution or fails, so the caller keeps its result.
        ''' </summary>
        Private Function EOSDewSum(Vz As Double(), K0 As Double(), T As Double, P As Double, PP As PropertyPackages.PropertyPackage) As Double
            Dim n As Integer = Vz.Length - 1
            Dim x(n) As Double
            Dim s As Double = 0.0#
            Try
                For j = 0 To n
                    x(j) = If(Vz(j) > 0.0# AndAlso K0(j) > 0.0#, Vz(j) / K0(j), 0.0#)
                Next
                If x.SumY <= 0.0# Then Return 0.0#
                x = x.NormalizeY()
                For it As Integer = 1 To 50
                    Dim K = PP.DW_CalcKvalue(x, Vz, T, P)
                    Dim xn(n) As Double
                    Dim trivial As Boolean = True
                    s = 0.0#
                    For j = 0 To n
                        If Vz(j) > 0.0# Then
                            If Double.IsNaN(K(j)) OrElse Double.IsInfinity(K(j)) OrElse K(j) <= 0.0# Then Return 0.0#
                            xn(j) = Vz(j) / K(j)
                            s += xn(j)
                            If Math.Abs(Log(K(j))) > 0.0001 Then trivial = False
                        End If
                    Next
                    If trivial Then Return 0.0#
                    Dim dx As Double = 0.0#
                    For j = 0 To n
                        xn(j) /= s
                        dx = Math.Max(dx, Math.Abs(xn(j) - x(j)))
                    Next
                    x = xn
                    If dx < 0.000001 Then Exit For
                Next
            Catch ex As Exception
                Return 0.0#
            End Try
            Return s
        End Function

        ''' <summary>
        ''' Liquid or vapour, for one phase with a single root of the equation of state: liquid above the line
        ''' ln(P/Ppc) = 5.373 (1 + w) (T/Tpc - 1), with the Kay's-rule critical temperature Tpc, critical
        ''' pressure Ppc and acentric factor w of the feed.
        ''' </summary>
        ''' <remarks>
        ''' Near the critical point the line is the Wilson vapour pressure curve of that pseudo-component; above
        ''' it, it is the similarity law of the Widom line (Banuti et al., J. Supercrit. Fluids 2017), which
        ''' separates liquid-like from vapour-like states. Every isotherm and every isobar crosses it once. For
        ''' CO2/N2 (0.94/0.06) at 298 K it lies at 78.9 bar (the mixture critical point is 299.96 K, 81.8 bar), so
        ''' the dense phase above the bubble point is liquid. Hot dense gases stay vapour (natural gas at 300 K up
        ''' to 460 bar), as the loop's own overshoot out of [0, 1] reports them.
        ''' </remarks>
        Private Function PTSingleIsLiquid(Vz As Double(), T As Double, P As Double, PP As PropertyPackages.PropertyPackage) As Boolean
            Dim Tc = PP.RET_VTC(), Pc = PP.RET_VPC(), w = PP.RET_VW()
            Dim Tpc As Double = 0.0, Ppc As Double = 0.0, wpc As Double = 0.0
            For j = 0 To Vz.Length - 1
                Tpc += Vz(j) * Tc(j)
                Ppc += Vz(j) * Pc(j)
                wpc += Vz(j) * w(j)
            Next
            Return P > Ppc * Exp(5.373 * (1.0 + wpc) * (T / Tpc - 1.0))
        End Function

        Protected Function ConvergeVF(IObj As InspectorItem, V As Double, Vz As Double(), Vx As Double(), Vy As Double(), Ki As Double(), P As Double, T As Double, PP As PropertyPackage, damplevel As Integer) As Object()

            Dim n As Integer = Vz.Length - 1

            Dim Vn(n) As String, Vx_ant(n), Vy_ant(n), Vp(n), Ki_ant(n), fi(n) As Double

            Dim ecount As Integer = 0
            Dim F, Vant, dF, e1, e2, e3 As Double
            Dim overshoot As Boolean = False
            Dim dfac As Double = dampingfactor

            IObj?.Paragraphs.Add(String.Format("Initial estimates for y: {0}", Vy.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Initial estimates for x: {0}", Vx.ToMathArrayString))

            Do

                IObj?.SetCurrent()

                Dim IObj2 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                Inspector.Host.CheckAndAdd(IObj2, "", "Flash_PT", "PT Flash Newton Iteration", "Pressure-Temperature Flash Algorithm Convergence Iteration Step")

                IObj2?.Paragraphs.Add(String.Format("This is the Newton convergence loop iteration #{0}. DWSIM will use the current values of y and x to calculate fugacity coefficients and update K using the Property Package rigorous models.", ecount))

                IObj2?.SetCurrent()

                Array.Copy(Ki, Ki_ant, n + 1)

                Ki = PP.DW_CalcKvalue(Vx, Vy, T, P)

                IObj2?.Paragraphs.Add(String.Format("K values where updated. Current values: {0}", Ki.ToMathArrayString))

                Array.Copy(Vy, Vy_ant, n + 1)
                Array.Copy(Vx, Vx_ant, n + 1)

                If V = 1.0# Then
                    Vy = Vz
                    Vx = Vy.DivideY(Ki).NormalizeY
                ElseIf V = 0.0# Then
                    Vx = Vz
                    Vy = Vx.MultiplyY(Ki).NormalizeY
                Else
                    Vy = Vz.MultiplyY(Ki).DivideY(Ki.AddConstY(-1).MultiplyConstY(V).AddConstY(1)).NormalizeY
                    Vx = Vy.DivideY(Ki).NormalizeY
                End If

                IObj2?.Paragraphs.Add(String.Format("y values (vapor phase composition) where updated. Current values: {0}", Vy.ToMathArrayString))
                IObj2?.Paragraphs.Add(String.Format("x values (liquid phase composition) where updated. Current values: {0}", Vx.ToMathArrayString))

                e1 = Vx.SubtractY(Vx_ant).AbsSumY
                e2 = Vy.SubtractY(Vy_ant).AbsSumY

                e3 = (V - Vant)

                IObj2?.Paragraphs.Add(String.Format("Current Vapor Fraction (<math_inline>\beta</math_inline>) error: {0}", e3))

                If Double.IsNaN(e1 + e2) Then

                    Dim ex As New Exception(Calculator.GetLocalString("PropPack_FlashError") & String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", T.ToString("N2"), P.ToString("N2"), Vz.ToArrayString()))
                    ex.Data.Add("DetailedDescription", L10n.T("The Flash Algorithm was unable to converge to a solution."))
                    ex.Data.Add("UserAction", L10n.T("Try another Property Package and/or Flash Algorithm."))
                    Throw ex

                ElseIf Math.Abs(e3) < 0.000001 And ecount > 0 Then

                    Exit Do

                Else

                    Vant = V

                    F = ZeroAbsentNaN(Vz.MultiplyY(Ki.AddConstY(-1).DivideY(Ki.AddConstY(-1).MultiplyConstY(V).AddConstY(1))), Vz).SumY
                    dF = ZeroAbsentNaN(Vz.NegateY.MultiplyY(Ki.AddConstY(-1).MultiplyY(Ki.AddConstY(-1)).DivideY(Ki.AddConstY(-1).MultiplyConstY(V).AddConstY(1)).DivideY(Ki.AddConstY(-1).MultiplyConstY(V).AddConstY(1))), Vz).SumY

                    IObj2?.Paragraphs.Add(String.Format("Current value of the Rachford-Rice error function: {0}", F))

                    ' Check R-R error first (primary convergence criterion)
                    If Abs(F) < etol Then Exit Do

                    ' Secondary criterion: V stabilized
                    If Math.Abs(e3) < 0.000001 And ecount > 0 Then Exit Do

                    If MaxVaporFraction < 1.0# Then

                        ' A non-volatile component is present. The Rachford-Rice function is monotonic in V, so
                        ' solve it by bracketing over [0, MaxVaporFraction] instead of a Newton step that
                        ' overshoots the near-unity root. The volatile K-value swings over orders of magnitude
                        ' between a solvent-rich and a polymer-rich liquid, so the physical two-phase root is an
                        ' unstable fixed point of plain successive substitution (it oscillates between all-liquid
                        ' and all-vapour). Damp the liquid fraction geometrically (it spans decades) to spiral in.
                        Dim Kloc = Ki
                        Dim rrf As Func(Of Double, Double) =
                            Function(vv) Vz.MultiplyY(Kloc.AddConstY(-1).DivideY(Kloc.AddConstY(-1).MultiplyConstY(vv).AddConstY(1))).SumY
                        Dim Vsolve As Double
                        If rrf(0.0#) <= 0.0# Then
                            Vsolve = 0.0#
                        ElseIf rrf(MaxVaporFraction) >= 0.0# Then
                            Vsolve = MaxVaporFraction
                        Else
                            Vsolve = Brent.BrentOpt3(0.0#, MaxVaporFraction, 20, 0.0000001, 100, rrf)
                        End If
                        Dim Lant As Double = 1.0# - Vant
                        Dim Lsolve As Double = 1.0# - Vsolve
                        If Lant > 0.0# AndAlso Lsolve > 0.0# Then
                            V = 1.0# - Lant * (Lsolve / Lant) ^ 0.3
                        Else
                            V = Vant + 0.3 * (Vsolve - Vant)
                        End If

                    Else

                        If damplevel = 1 Then
                            dfac = (ecount + 1) * 0.2
                            If dfac > 1.0 Then dfac = 1.0
                            If -F / dF * dfac + Vant > 1.0 Or -F / dF * dfac + Vant < 0.0 Then
                                dfac /= 10
                            End If
                        ElseIf damplevel = 2 Then
                            dfac = (ecount + 1) * 0.05
                            If dfac > 1.0 Then dfac = 1.0
                            If -F / dF * dfac + Vant > 1.0 Or -F / dF * dfac + Vant < 0.0 Then
                                dfac /= 50
                            End If
                        End If

                        V = -F / dF * dfac + Vant

                        If LimitVaporFraction Then
                            If V < 0.0 Then
                                overshoot = True
                                V = 0.0
                                Exit Do
                            End If
                            If V > MaxVaporFraction Then
                                overshoot = True
                                V = MaxVaporFraction
                                Exit Do
                            End If
                        End If

                    End If

                    IObj2?.Paragraphs.Add(String.Format("Updated Vapor Fraction (<math_inline>\beta</math_inline>) value: {0}", V))

                End If

                ecount += 1

                If Double.IsNaN(V) Then
                    Dim ex As New Exception(Calculator.GetLocalString("PropPack_FlashTPVapFracError") & String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", T.ToString("N2"), P.ToString("N2"), Vz.ToArrayString()))
                    ex.Data.Add("DetailedDescription", L10n.T("The Flash Algorithm was unable to converge to a solution."))
                    ex.Data.Add("UserAction", L10n.T("Try another Property Package and/or Flash Algorithm."))
                    Throw ex
                End If
                If ecount > maxit_e Then
                    'the Newton step on V with K lagged one iteration cycles when K moves strongly with the phase
                    'compositions (H2S in an ionic liquid, 298 K, 7.5 bar: V between 0.26 and 0.62 for all the
                    'iterations); before giving up, for a feed with a compound whose vapour pressure is below
                    '1e-10 P (an ionic liquid), damped successive substitution from the last K values
                    Dim rd As Object() = Nothing
                    Try
                        Dim vpd = PP.RET_VPVAP(T)
                        Dim nnv As Boolean = False
                        For j = 0 To n
                            If Vz(j) > 0.0# AndAlso vpd(j) > 0.0# AndAlso vpd(j) < 0.0000000001 * P Then nnv = True
                        Next
                        If nnv Then rd = ConvergeVFDamped(Vz, Ki, P, T, PP)
                    Catch exd As Exception
                        rd = Nothing
                    End Try
                    If rd IsNot Nothing Then Return rd
                    Dim ex As New Exception(Calculator.GetLocalString("PropPack_FlashMaxIt2") & String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", T.ToString("N2"), P.ToString("N2"), Vz.ToArrayString()))
                    ex.Data.Add("DetailedDescription", L10n.T("The Flash Algorithm was unable to converge to a solution."))
                    ex.Data.Add("UserAction", L10n.T("Try another Property Package and/or Flash Algorithm."))
                    Throw ex
                End If

                WriteDebugInfo("PT Flash [NL]: Iteration #" & ecount & ", VF = " & V)

                If Math.IEEERemainder(ecount, 5) > 0.0 Then
                    If Not PP.CurrentMaterialStream.Flowsheet Is Nothing Then
                        If Not PP.CurrentMaterialStream.Flowsheet Is Nothing Then
                            PP.CurrentMaterialStream.Flowsheet.CheckStatus()
                        End If
                    End If
                End If

                IObj2?.Close()

            Loop

            Return New Object() {V, Vx, Vy, Ki, F, ecount, overshoot}

        End Function

        ''' <summary>
        ''' Zeroes the NaN terms of compounds absent from the feed in a Rachford-Rice vector (returns the same array).
        ''' </summary>
        ''' <remarks>
        ''' An absent compound with K below the resolution of 1 (K - 1 = -1 in double precision: glucose or maltose
        ''' near ambient temperature, K ~ 1e-20) makes 1 + V (K - 1) exactly zero at V = 1, and its term, 0/0 or
        ''' 0 * Inf, turned the whole sum or estimate into NaN. Finite terms are left untouched.
        ''' </remarks>
        Friend Shared Function ZeroAbsentNaN(terms As Double(), Vz As Double()) As Double()
            For i As Integer = 0 To terms.Length - 1
                If Vz(i) = 0.0# AndAlso Double.IsNaN(terms(i)) Then terms(i) = 0.0#
            Next
            Return terms
        End Function

        ''' <summary>
        ''' Successive substitution with the vapour fraction solved exactly at each step and K damped in ln K
        ''' (the step halves whenever the change in K grows), for a run of ConvergeVF that reached its iteration
        ''' limit. Returns the result in the form of ConvergeVF, or Nothing when it does not converge either.
        ''' </summary>
        Private Function ConvergeVFDamped(Vz As Double(), K0 As Double(), P As Double, T As Double, PP As PropertyPackage) As Object()

            Dim n As Integer = Vz.Length - 1
            Dim K As Double() = DirectCast(K0.Clone(), Double())
            Dim Vmax As Double = MaxVaporFraction
            Dim w As Double = 0.5, dkprev As Double = Double.MaxValue
            Dim V As Double, Vx As Double(), Vy As Double()

            For it As Integer = 1 To 4 * maxit_e
                Dim Kc As Double() = K
                Dim rr As Func(Of Double, Double) = Function(vv) Vz.MultiplyY(Kc.AddConstY(-1).DivideY(Kc.AddConstY(-1).MultiplyConstY(vv).AddConstY(1))).SumY
                If rr(0.0#) <= 0.0# Then
                    V = 0.0#
                ElseIf rr(Vmax) >= 0.0# Then
                    V = Vmax
                Else
                    V = Brent.BrentOpt3(0.0#, Vmax, 20, 0.0000000001, 100, rr)
                End If
                Vx = Vz.DivideY(Kc.AddConstY(-1).MultiplyConstY(V).AddConstY(1)).NormalizeY()
                Vy = Vx.MultiplyY(Kc).NormalizeY()
                Dim Knew = PP.DW_CalcKvalue(Vx, Vy, T, P)
                Dim dk As Double = 0.0
                For j = 0 To n
                    If Vz(j) > 0.0 Then dk = Math.Max(dk, Math.Abs(Log(Knew(j) / Kc(j))))
                Next
                If Double.IsNaN(dk) OrElse Double.IsInfinity(dk) Then Return Nothing
                If dk < 0.000001 Then
                    Return New Object() {V, Vx, Vy, Knew, rr(V), maxit_e + it, False}
                End If
                If dk > dkprev Then w = Math.Max(0.5 * w, 0.05)
                dkprev = dk
                Dim Kd(n) As Double
                For j = 0 To n
                    If Vz(j) > 0.0 AndAlso Kc(j) > 0.0 AndAlso Knew(j) > 0.0 Then
                        Kd(j) = Exp(Log(Kc(j)) + w * Log(Knew(j) / Kc(j)))
                    Else
                        Kd(j) = Knew(j)
                    End If
                Next
                K = Kd
            Next

            Return Nothing

        End Function

        Private Function ConvergeVF2(Vmin As Double, Vmax As Double, V As Double, Vz As Double(), Vx As Double(), Vy As Double(), Ki As Double(), P As Double, T As Double, PP As PropertyPackage) As Object()

            Dim F As Double = 0.0

            Dim EvalF As Func(Of Double, Double) = Function(Vvar)

                                                       V = Vvar

                                                       Ki = PP.DW_CalcKvalue(Vx, Vy, T, P)

                                                       If V = 1.0# Then
                                                           Vy = Vz
                                                           Vx = Vy.DivideY(Ki).NormalizeY
                                                       ElseIf V = 0.0# Then
                                                           Vx = Vz
                                                           Vy = Vx.MultiplyY(Ki).NormalizeY
                                                       Else
                                                           Vy = Vz.MultiplyY(Ki).DivideY(Ki.AddConstY(-1).MultiplyConstY(V).AddConstY(1)).NormalizeY
                                                           Vx = Vy.DivideY(Ki).NormalizeY
                                                       End If

                                                       F = Vz.MultiplyY(Ki.AddConstY(-1).DivideY(Ki.AddConstY(-1).MultiplyConstY(V).AddConstY(1))).SumY

                                                       Return F ^ 2

                                                   End Function

            Dim bt As New BrentOpt.BrentMinimize

            V = bt.brentoptimize2(Vmin, Vmax, 1.0E-18, Function(x)
                                                           If x >= 0 And x <= 1 Then
                                                               Return EvalF.Invoke(x)
                                                           Else
                                                               Return 10000000000.0
                                                           End If
                                                       End Function)

            Return New Object() {V, Vx, Vy, Ki, F, 0.0}

        End Function

        Public Overrides Function Flash_PH(ByVal Vz As Double(), ByVal P As Double, ByVal H As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim result As Object()

            Dim estimate As Interfaces.IConvergenceHelperResponse = Nothing

            If Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates Or
                    Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions Then

                estimate = DWSIM.SharedClasses.AI.ConvergenceAssistant.SolutionProvider?.GetSolutionEstimate(
                   New DWSIM.AI.ConvergenceAssistant.Classes.ConvergenceHelperRequest With {
                   .CompoundNames = PP.RET_VNAMES(),
                   .NumberOfCompounds = Vz.Count,
                   .MixtureMolarFlows = Vz,
                   .ModelName = PP.ComponentName,
                   .Pressure = P,
                   .MassEnthalpy = H,
                   .Temperature = Tref,
                   .RequestType = Interfaces.ConvergenceHelperRequestType.PHFlash
               })

            End If

            Dim calcex As Exception

            Try

                If estimate IsNot Nothing And (Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates Or
                    Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions) Then

                    result = Flash_PH_0(Vz, P, H, estimate.Temperature, PP, True, estimate.KValuesVL1)

                Else

                    result = Flash_PH_0(Vz, P, H, Tref, PP, ReuseKI, PrevKi)

                End If

                Return result

            Catch ex As Exception

                calcex = ex

            End Try

            If Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_2Pass Or
                        Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions_2Pass Then

                estimate = DWSIM.SharedClasses.AI.ConvergenceAssistant.SolutionProvider?.GetSolutionEstimate(
                               New DWSIM.AI.ConvergenceAssistant.Classes.ConvergenceHelperRequest With {
                               .CompoundNames = PP.RET_VNAMES(),
                               .NumberOfCompounds = Vz.Count,
                               .MixtureMolarFlows = Vz,
                               .ModelName = PP.ComponentName,
                               .Pressure = P,
                               .MassEnthalpy = H,
                               .Temperature = Tref,
                               .RequestType = Interfaces.ConvergenceHelperRequestType.PHFlash
                           })

                If estimate IsNot Nothing Then

                    Try

                        result = Flash_PH_0(Vz, P, H, estimate.Temperature, PP, True, estimate.KValuesVL1)

                    Catch ex As Exception

                        If Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions Or
                        Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Solutions Then

                            If estimate IsNot Nothing Then

                                Return New Object() {estimate.Liquid1MolarFlows.Sum,
                                    estimate.VaporMolarFlows.Sum,
                                    estimate.Liquid1MolarFlows.NormalizeY(),
                                    estimate.VaporMolarFlows.NormalizeY(),
                                    estimate.Temperature, 0, estimate.KValuesVL1,
                                    0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector}

                            Else

                                Throw New Exception(L10n.T("{0}: Unable to calculate PH Flash with P = {1} and H = {2}, molar fractions = {3}", PP.ComponentName, P, H, Vz.ToArrayString(PP.RET_VNAMES(), "G3")))

                            End If

                        Else

                            Throw New Exception(L10n.T("{0}: Unable to calculate PH Flash with P = {1} and H = {2}, molar fractions = {3}", PP.ComponentName, P, H, Vz.ToArrayString(PP.RET_VNAMES(), "G3")))

                        End If

                    End Try

                Else

                    Throw calcex

                End If

            Else

                Throw calcex

            End If

            Return Nothing

        End Function

        Public Function Flash_PH_0(ByVal Vz As Double(), ByVal P As Double, ByVal H As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PH", Name & " (PH Flash)", "Pressure-Enthalpy Flash Algorithm Routine")

            IObj?.Paragraphs.Add("The PH Flash calculates the equilibrium temperature and phase distribution given the mixture's pressure and overall enthalpy.")

            IObj?.SetCurrent()

            Dim FlashType As String = FlashSettings(Interfaces.Enums.FlashSetting.ForceEquilibriumCalculationType)
            Dim trigger As Boolean = False

            If FlashType = "Default" Or FlashType = "SVLE" Or FlashType = "SVLLE" Then
                Dim hres = PerformHeuristicsTest(Vz, Tref, P, PP)
                trigger = hres.SolidPhase
            End If

            If PP.EffectiveForcedSolids(Vz).Count > 0 Then trigger = False

            If Me.FlashSettings(Interfaces.Enums.FlashSetting.NL_FastMode) = False Or
                PP.AUX_IS_SINGLECOMP(Phase.Mixture) Or trigger Then

                IObj?.Paragraphs.Add("Using the normal version of the PH Flash Algorithm.")
                IObj?.Close()

                Dim haserror As Boolean = True
                Try
                    Return Flash_PH_2(Vz, P, H, Tref, PP, ReuseKI, PrevKi)
                    haserror = False
                Catch ex As Exception
                End Try
                If haserror Then
                    Return Flash_PH_1(Vz, P, H, Tref, PP, ReuseKI, PrevKi)
                End If

            Else

                IObj?.Paragraphs.Add("Using the fast version of the PH Flash Algorithm.")
                IObj?.Close()

                Return Flash_PH_1(Vz, P, H, Tref, PP, ReuseKI, PrevKi)

            End If

        End Function

        Public Overrides Function Flash_PS(ByVal Vz As Double(), ByVal P As Double, ByVal S As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim result As Object()

            Dim estimate As Interfaces.IConvergenceHelperResponse = Nothing

            If Settings.AIAssistedConvergenceLevel > 0 Then

                estimate = DWSIM.SharedClasses.AI.ConvergenceAssistant.SolutionProvider?.GetSolutionEstimate(
                   New DWSIM.AI.ConvergenceAssistant.Classes.ConvergenceHelperRequest With {
                   .CompoundNames = PP.RET_VNAMES(),
                   .NumberOfCompounds = Vz.Count,
                   .MixtureMolarFlows = Vz,
                   .ModelName = PP.ComponentName,
                   .Pressure = P,
                   .MassEntropy = S,
                   .Temperature = Tref,
                   .RequestType = Interfaces.ConvergenceHelperRequestType.PSFlash
               })

            End If

            Try

                If estimate IsNot Nothing And (Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates Or
                    Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions) Then


                    result = Flash_PS_0(Vz, P, S, estimate.Temperature, PP, True, estimate.KValuesVL1)

                Else

                    result = Flash_PS_0(Vz, P, S, Tref, PP, ReuseKI, PrevKi)

                End If

                Return result

            Catch ex As Exception

                If Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions Or
                        Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Solutions Then

                    If estimate IsNot Nothing Then

                        Return New Object() {estimate.Liquid1MolarFlows.Sum,
                            estimate.VaporMolarFlows.Sum,
                            estimate.Liquid1MolarFlows.NormalizeY(),
                            estimate.VaporMolarFlows.NormalizeY(),
                            estimate.Temperature, 0, estimate.KValuesVL1,
                            0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector}

                    Else

                        Throw New Exception(L10n.T("{0}: Unable to calculate PS Flash with P = {1} and S = {2}, molar fractions = {3}", PP.ComponentName, P, S, Vz.ToArrayString(PP.RET_VNAMES(), "G3")))

                    End If

                Else

                    Throw New Exception(L10n.T("{0}: Unable to calculate PS Flash with P = {1} and S = {2}, molar fractions = {3}", PP.ComponentName, P, S, Vz.ToArrayString(PP.RET_VNAMES(), "G3")))

                End If

            End Try

            Return Nothing

        End Function

        Public Function Flash_PS_0(ByVal Vz As Double(), ByVal P As Double, ByVal S As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PS", Name & " (PS Flash)", "Pressure-Entropy Flash Algorithm Routine")

            IObj?.Paragraphs.Add("The PS Flash calculates the equilibrium temperature and phase distribution given the mixture's pressure and overall entropy.")

            IObj?.SetCurrent()

            Dim FlashType As String = FlashSettings(Interfaces.Enums.FlashSetting.ForceEquilibriumCalculationType)
            Dim trigger As Boolean = False

            If FlashType = "Default" Or FlashType = "SVLE" Or FlashType = "SVLLE" Then
                Dim hres = PerformHeuristicsTest(Vz, Tref, P, PP)
                trigger = hres.SolidPhase
            End If

            If PP.EffectiveForcedSolids(Vz).Count > 0 Then trigger = False

            If Me.FlashSettings(Interfaces.Enums.FlashSetting.NL_FastMode) = False Or
                PP.AUX_IS_SINGLECOMP(Phase.Mixture) Or trigger Then
                IObj?.Paragraphs.Add("Using the normal version of the PS Flash Algorithm.")
                IObj?.Close()
                'as Flash_PH_0: the fast version when the normal one fails, which it does where the bubble or dew
                'point it starts from does not exist (above the cricondenbar)
                Try
                    Return Flash_PS_2(Vz, P, S, Tref, PP, ReuseKI, PrevKi)
                Catch ex As Exception
                End Try
                Return Flash_PS_1(Vz, P, S, Tref, PP, ReuseKI, PrevKi)
            Else
                IObj?.Paragraphs.Add("Using the fast version of the PS Flash Algorithm.")
                IObj?.Close()
                Return Flash_PS_1(Vz, P, S, Tref, PP, ReuseKI, PrevKi)
            End If
        End Function

        Public Function Flash_PH_1(ByVal Vz As Double(), ByVal P As Double, ByVal H As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PH", Name & " (PH Flash - Fast Mode)", "Pressure-Enthalpy Flash Algorithm Routine (Fast Mode)")

            IObj?.Paragraphs.Add("The PH Flash in fast mode uses two nested loops (hence the name) to calculate temperature and phase distribution. 
                                    The external one converges the temperature, while the internal one finds the phase distribution for the current temperature estimate in the external loop.
                                    The algorithm converges when the calculated overall enthalpy for the tentative phase distribution and temperature matches the specified one.")

            IObj?.SetCurrent()

            Dim i, n, ecount As Integer
            Dim d1, d2 As Date, dt As TimeSpan
            Dim L1, L2, V, T, Pf, Sx As Double

            d1 = Date.Now

            n = Vz.Length - 1

            Hf = H
            Pf = P

            Dim Vn(n) As String, Vx1(n), Vx2(n), Vy(n), Vs(n), Ki(n) As Double

            Vn = PP.RET_VNAMES()

            Dim maxitEXT As Integer = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Maximum_Number_Of_External_Iterations)
            Dim tolEXT As Double = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_External_Loop_Tolerance).ToDoubleFromInvariant

            Dim Tmin, Tmax, maxDT As Double

            Tmax = 10000.0#
            Tmin = 20.0#
            maxDT = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_MaximumTemperatureChange).ToDoubleFromInvariant

            Dim fx, fx2, fx_ant, dfdx, x1, dx As Double

            Dim cnt As Integer

            If Tref = 0.0# Then Tref = 298.15
            T = Tref

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))

            IObj?.Paragraphs.Add(String.Format("Pressure: {0} Pa", P))
            IObj?.Paragraphs.Add(String.Format("Enthalpy: {0} kJ/kg", H))
            IObj?.Paragraphs.Add(String.Format("Compounds: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Initial estimate for T: {0} K", T))

            cnt = 0
            x1 = Tref

            Dim x_prev As Double = Double.NaN
            Dim fx_secant As Double = Double.NaN
            Dim signChanges As Integer = 0
            Dim Ki_est As Double() = Nothing

            ' Continuous bracket tracking: T values where Herror has opposite signs
            Dim T_bracket_pos As Double = Double.NaN  ' T where fx > 0 (T too low)
            Dim T_bracket_neg As Double = Double.NaN  ' T where fx < 0 (T too high)
            Dim fx_bracket_pos As Double = Double.NaN
            Dim fx_bracket_neg As Double = Double.NaN

            'The enthalpy error by temperature, kept for the whole flash: the Newton steps, the bracket and its
            'fallbacks come back to temperatures already evaluated (a step clamped to the maximum change lands on a
            'bracket end it already knew, and the bracket solver starts from both ends).
            Dim herrCache As New Dictionary(Of Double, Double)
            Dim herrPT As Func(Of Double, Double) =
                Function(tv)
                    Dim hv As Double
                    If herrCache.TryGetValue(tv, hv) Then Return hv
                    hv = Herror("PT", tv, P, Vz, PP, Ki_est IsNot Nothing, Ki_est)(0)
                    herrCache(tv) = hv
                    Return hv
                End Function
            'A temperature interval does not bound enthalpy error near a vaporization front.
            'Use the configured absolute enthalpy tolerance for every bracketed exit.
            Dim bisectEnthalpy As Func(Of Double, Double, Double) =
                Function(ta, tb)
                    Try
                        Dim lo = Math.Min(ta, tb)
                        Dim hi = Math.Max(ta, tb)
                        Dim flo As Double = herrPT(lo)
                        Dim fhi As Double = herrPT(hi)
                        If Double.IsNaN(flo) OrElse Double.IsNaN(fhi) Then Return Double.NaN
                        If Math.Abs(flo) <= tolEXT Then Return lo
                        If Math.Abs(fhi) <= tolEXT Then Return hi
                        If Math.Sign(flo) = Math.Sign(fhi) Then Return Double.NaN
                        'Illinois (regula falsi with the stale end halved): superlinear where H(T) is smooth, which
                        'bisection is not; inside a two-phase region a juice gains 1500 kJ/kg per K, and bisection
                        'needed some 25 halvings of the bracket to reach tolEXT
                        Dim side As Integer = 0
                        For bcnt As Integer = 0 To 200
                            Dim mid = (lo * fhi - hi * flo) / (fhi - flo)
                            If Not (mid > lo AndAlso mid < hi) Then mid = lo + (hi - lo) / 2.0
                            Dim fmid As Double = herrPT(mid)
                            If Double.IsNaN(fmid) Then Return Double.NaN
                            If Math.Abs(fmid) <= tolEXT Then Return mid
                            If mid = lo OrElse mid = hi Then Return Double.NaN
                            If Math.Sign(fmid) = Math.Sign(flo) Then
                                lo = mid
                                flo = fmid
                                If side = -1 Then fhi /= 2.0
                                side = -1
                            Else
                                hi = mid
                                fhi = fmid
                                If side = 1 Then flo /= 2.0
                                side = 1
                            End If
                        Next
                        Return Double.NaN
                    Catch ex As OperationCanceledException
                        Throw
                    Catch ex As Exception
                        'a flash that fails inside the bracket: let the caller take its fallback
                        Return Double.NaN
                    End Try
                End Function

            Do

                IObj?.SetCurrent()

                Dim IObj2 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                Inspector.Host.CheckAndAdd(IObj2, "", "Flash_PH", "PH Flash Newton/Secant Iteration", "Pressure-Enthalpy Flash Algorithm (Fast Mode) Convergence Iteration Step")

                IObj2?.Paragraphs.Add(String.Format("This is the convergence loop iteration #{0}. Current T estimate: {1} K", cnt, x1))

                fx_ant = fx

                If Not herrCache.TryGetValue(x1, fx) Then

                    Dim herrobj As Object

                    IObj2?.SetCurrent()
                    herrobj = Herror("PT", x1, P, Vz, PP, Ki_est IsNot Nothing, Ki_est)
                    fx = herrobj(0)
                    herrCache(x1) = fx

                    ' Extract Ki from result for reuse in next iteration
                    Dim Vy_tmp = DirectCast(herrobj(4), Double())
                    Dim Vx1_tmp = DirectCast(herrobj(5), Double())
                    Ki_est = New Double(n) {}
                    For i = 0 To n
                        If Vx1_tmp(i) > 1.0E-20 Then
                            Ki_est(i) = Vy_tmp(i) / Vx1_tmp(i)
                        Else
                            Ki_est(i) = 1.0
                        End If
                    Next

                End If

                IObj2?.Paragraphs.Add(String.Format("Current Enthalpy error: {0} kJ/kg", fx))

                If Double.IsNaN(fx) Then
                    IObj2?.Close()
                    Dim ex As New Exception(L10n.T("PH Flash [NL]: Invalid result: Temperature did not converge.{0}", String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", T.ToString("N2"), P.ToString("N2"), Vz.ToArrayString())))
                    ex.Data.Add("DetailedDescription", L10n.T("The Flash Algorithm was unable to converge to a solution."))
                    ex.Data.Add("UserAction", L10n.T("Try another Property Package and/or Flash Algorithm."))
                    Throw ex
                End If

                ' Update bracket tracking: keep the tightest bracket found
                If fx > 0 Then
                    If Double.IsNaN(T_bracket_pos) OrElse Math.Abs(fx) < Math.Abs(fx_bracket_pos) Then
                        T_bracket_pos = x1
                        fx_bracket_pos = fx
                    End If
                ElseIf fx < 0 Then
                    If Double.IsNaN(T_bracket_neg) OrElse Math.Abs(fx) < Math.Abs(fx_bracket_neg) Then
                        T_bracket_neg = x1
                        fx_bracket_neg = fx
                    End If
                End If

                ' Convergence check (absolute enthalpy error, in kJ/kg). A relative check of
                ' Abs(fx / H) < 0.0001 used to sit here as well, but with H on the order of 1000 kJ/kg
                ' it accepts an error near 0.1 kJ/kg, which is far coarser than tolEXT. Downstream that
                ' quantizes an applied duty: a reactor feeding the flash small per-step enthalpy
                ' changes sees a whole range of duties collapse onto the same outlet temperature.
                If Abs(fx) <= tolEXT Then Exit Do

                ' Track sign changes for oscillation detection
                If cnt > 0 AndAlso Math.Sign(fx) <> Math.Sign(fx_ant) Then
                    signChanges += 1
                End If

                ' Bracket found (or the steps oscillate): solve the enthalpy residual on the bracket. H(T) is
                ' monotonic, so a bracket holds the root; Newton steps clamped to the maximum temperature change
                ' only bounced between its ends.
                If signChanges >= 3 OrElse (Not Double.IsNaN(T_bracket_pos) AndAlso Not Double.IsNaN(T_bracket_neg)) Then

                    If Not Double.IsNaN(T_bracket_pos) AndAlso Not Double.IsNaN(T_bracket_neg) Then
                        x1 = bisectEnthalpy(T_bracket_pos, T_bracket_neg)
                        If Double.IsNaN(x1) Then
                            'the residual is not resolvable to tolEXT on this bracket (flash noise or a
                            'jump): keep the previous answer
                            Dim bmin As New Brent
                            Dim Kbrent = Ki_est
                            Dim Ta = Math.Min(T_bracket_pos, T_bracket_neg)
                            Dim Tb = Math.Max(T_bracket_pos, T_bracket_neg)
                            If Tb - Ta <= 1.0E-6 * Ta Then
                                x1 = 0.5 * (Ta + Tb)
                            Else
                                x1 = bmin.BrentOpt2(Ta, Tb, 100, tolEXT, maxitEXT,
                                    Function(tval)
                                        Return herrPT(tval)
                                    End Function)
                            End If
                        End If
                        Exit Do
                    Else
                        ' Cannot bracket, fall back to rigorous mode
                        IObj2?.Close()
                        IObj?.Close()
                        Return Flash_PH_2(Vz, P, H, x1, PP, ReuseKI, PrevKi)
                    End If

                End If

                ' Central-difference derivative over a coarse step. A one-sided or secant estimate is
                ' unreliable in the two-phase region at these conditions: the mixture enthalpy rises
                ' almost vertically across the vaporization front, so a step landing on the far side
                ' returns a slope that is either enormous (the Newton step stalls and the flash runs
                ' out of iterations) or the wrong sign (the step diverges upward to a spurious
                ' all-vapour root). Averaging a step on each side, over a coarse interval, tracks the
                ' real local slope, which is how the pre-net10 algorithm stayed stable here.
                Dim eps_fd As Double = Math.Max(0.1, Math.Min(1.0, x1 * 0.002))
                IObj2?.SetCurrent()
                Dim fxp As Double = herrPT(x1 + eps_fd)
                Dim fxm As Double = herrPT(x1 - eps_fd)
                dfdx = (fxp - fxm) / (2.0 * eps_fd)

                ' Guard against near-zero derivative
                If Math.Abs(dfdx) < 1.0E-20 Then
                    dfdx = -Math.Sign(fx) * 1.0E-20
                End If

                ' dH/dT is physically positive (Cp > 0), so d(Hspec - Hcalc)/dT is negative. A
                ' non-negative estimate here comes from two-phase flash noise near a vaporization
                ' front and would drive the step the wrong way (up into the riser and on to a
                ' spurious all-vapour root). Reject it and step a bounded amount in the correct
                ' direction (fx > 0 means T too low), which builds a bracket for the bisection
                ' safeguard below to finish on.
                If dfdx >= 0.0 Then
                    dx = -Math.Sign(fx) * maxDT
                Else
                    dx = fx / dfdx
                    If Abs(dx) > maxDT Then dx = maxDT * Sign(dx)
                End If

                x_prev = x1
                fx_secant = fx
                x1 = x1 - dx

                ' Clamp temperature to physically meaningful range
                If x1 < Tmin Then x1 = Tmin + (Tref - Tmin) * 0.1
                If x1 > Tmax Then x1 = Tmax - (Tmax - Tref) * 0.1

                ' If we have a bracket and the Newton/secant step went outside it, use bisection instead
                If Not Double.IsNaN(T_bracket_pos) AndAlso Not Double.IsNaN(T_bracket_neg) Then
                    Dim bracketLo = Math.Min(T_bracket_pos, T_bracket_neg)
                    Dim bracketHi = Math.Max(T_bracket_pos, T_bracket_neg)
                    If x1 < bracketLo OrElse x1 > bracketHi Then
                        ' Step went outside bracket: use bisection (safer)
                        x1 = (bracketLo + bracketHi) / 2.0
                    End If
                End If

                IObj2?.Paragraphs.Add(String.Format("Updated Temperature estimate: {0} K", x1))

                'Stalled: the temperature moves less than 1e-5 K and the enthalpy error has stopped falling. A
                'three-phase PT flash that starts from the answer at the previous temperature resolves the
                'enthalpy to about 0.01 kJ/kg, against a tolEXT of 1e-4: its errors and that of the first (cold)
                'flash disagree in sign at the same temperature, the bracket closes on the start temperature, and
                'the loop ran all its iterations (300 PT flashes) before keeping that temperature anyway.
                If cnt > 0 AndAlso Math.Abs(x1 - x_prev) < 0.00001 AndAlso Math.Abs(fx) >= 0.5 * Math.Abs(fx_ant) Then
                    IObj2?.Close()
                    Exit Do
                End If

                cnt += 1

                IObj2?.Close()

            Loop Until cnt > maxitEXT Or Double.IsNaN(x1)

            IObj?.Paragraphs.Add(String.Format("The PH Flash algorithm converged in {0} iterations. Final Temperature value: {1} K", cnt, x1))

            T = x1

            IObj?.Close()

            Dim notConverged As Boolean = Double.IsNaN(T) OrElse T <= Tmin OrElse T >= Tmax OrElse cnt > maxitEXT
            Dim haveBracket As Boolean = Not Double.IsNaN(T_bracket_pos) AndAlso Not Double.IsNaN(T_bracket_neg)

            ' Fast mode ran out of iterations but the root is bracketed (Herror changed sign between
            ' two tracked temperatures). H(T) is monotonic, so bisect the bracket to finish rather
            ' than hand off to the rigorous mode, whose bubble/dew phase test is itself unreliable at
            ' high pressure here and can return a spurious all-vapour temperature far from the spec.
            If notConverged AndAlso haveBracket Then
                T = bisectEnthalpy(T_bracket_pos, T_bracket_neg)
                If Double.IsNaN(T) Then
                    'not resolvable to tolEXT: keep the previous answer
                    Dim lo As Double = Math.Min(T_bracket_pos, T_bracket_neg)
                    Dim hi As Double = Math.Max(T_bracket_pos, T_bracket_neg)
                    Dim flo As Double = herrPT(lo)
                    Dim bcnt As Integer = 0
                    Do
                        Dim mid As Double = (lo + hi) / 2.0
                        Dim fmid As Double = herrPT(mid)
                        If Double.IsNaN(fmid) Then Exit Do
                        If Math.Abs(fmid) <= tolEXT OrElse (hi - lo) < 0.0005 Then
                            lo = mid : hi = mid : Exit Do
                        End If
                        If Math.Sign(fmid) = Math.Sign(flo) Then
                            lo = mid : flo = fmid
                        Else
                            hi = mid
                        End If
                        bcnt += 1
                    Loop Until bcnt > 200
                    T = (lo + hi) / 2.0
                End If
                notConverged = Double.IsNaN(T) OrElse T <= Tmin OrElse T >= Tmax
            End If

            If notConverged Then
                'switch to mode 2 if it doesn't converge using fast mode and no bracket was found.
                WriteDebugInfo("PH Flash [NL]: Didn't converge in fast mode. Switching to rigorous...")
                Return Flash_PH_2(Vz, P, H, Tref, PP, ReuseKI, PrevKi)
            Else
                ' Reuse converged Ki as initial estimate for the final Flash_PT
                Dim useKi As Boolean = Ki_est IsNot Nothing
                If useKi Then Ki = Ki_est
                If PTFlashFunction IsNot Nothing Then
                    Dim tmp = PTFlashFunction.Invoke(Vz, P, T, PP, useKi, Ki)
                    L1 = tmp(0)
                    V = tmp(1)
                    Vx1 = tmp(2)
                    Vy = tmp(3)
                    ecount = tmp(4)
                    L2 = tmp(5)
                    Vx2 = tmp(6)
                    Sx = tmp(7)
                    Vs = tmp(8)
                Else
                    Dim tmp = Me.Flash_PT(Vz, P, T, PP, useKi, Ki)
                    L1 = tmp(0)
                    V = tmp(1)
                    Vx1 = tmp(2)
                    Vy = tmp(3)
                    ecount = tmp(4)
                    L2 = tmp(5)
                    Vx2 = tmp(6)
                    Sx = tmp(7)
                    Vs = tmp(8)
                End If
                For i = 0 To n
                    If Vx1(i) > 1.0E-20 Then
                        Ki(i) = Vy(i) / Vx1(i)
                    Else
                        Ki(i) = 1.0E+20
                    End If
                Next
                d2 = Date.Now
                dt = d2 - d1
                WriteDebugInfo("PH Flash [NL]: Converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")
                IObj?.Paragraphs.Add("The algorithm converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")

                If SharedClasses.AI.ConvergenceAssistant.Manager IsNot Nothing Then
                    DWSIM.SharedClasses.AI.ConvergenceAssistant.Manager?.StoreData(
                        New AI.ConvergenceAssistant.Classes.ConvergenceHelperTrainingData With {
                        .CompoundNames = PP.RET_VNAMES(), .ModelName = PP.ComponentName, .NumberOfCompounds = Ki.Count,
                        .Temperature = T.ToString("F4", CultureInfo.InvariantCulture),
                        .Pressure = P.ToString("F4", CultureInfo.InvariantCulture),
                        .MassEnthalpy = H.ToString("F4", CultureInfo.InvariantCulture),
                        .VaporMolarFraction = V.ToString("F4", CultureInfo.InvariantCulture),
                        .Liquid1MolarFlows = Vx1.MultiplyConstY(L1).ToString("F4"),
                        .VaporMolarFlows = Vy.MultiplyConstY(V).ToString("F4"),
                        .KValuesVL1 = Ki.ToString("F4"),
                        .MixtureMolarFlows = Vz.ToString("F4"),
                        .RequestType = Interfaces.ConvergenceHelperRequestType.PHFlash})
                End If

                Return New Object() {L1, V, Vx1, Vy, T, ecount, Ki, L2, Vx2, Sx, Vs}

            End If

        End Function

        Public Function Flash_PH_2(ByVal Vz As Double(), ByVal P As Double, ByVal H As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PH", Name & " (PH Flash - Default Mode)", "Pressure-Enthalpy Flash Algorithm Routine (Normal Mode)")

            IObj?.Paragraphs.Add("The PH Flash in default mode calculates the enthalpy at mixture bubble and dew points, in order to determine the state of the mixture. 
                                  It then converges the temperature or vapor fraction depending on the estimated state.")

            IObj?.SetCurrent()

            Dim doparallel As Boolean = Settings.EnableParallelProcessing

            Dim i, n, ecount As Integer
            Dim d1, d2 As Date, dt As TimeSpan
            Dim L1, L2, V, T, Pf, Sx As Double

            Dim resultFlash As Object
            Dim Tb, Td, Hb, Hd As Double
            Dim ErrRes As Object

            d1 = Date.Now

            n = Vz.Length - 1

            Hf = H
            Pf = P

            Dim Vn(n) As String, Vx1(n), Vx2(n), Vy(n), Vs(n), Ki(n), Ki_ant(n), fi(n) As Double

            Vn = PP.RET_VNAMES()
            fi = Vz.Clone

            Dim maxitINT As Integer = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Maximum_Number_Of_Internal_Iterations)
            Dim maxitEXT As Integer = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Maximum_Number_Of_External_Iterations)
            Dim tolINT As Double = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Internal_Loop_Tolerance).ToDoubleFromInvariant
            Dim tolEXT As Double = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_External_Loop_Tolerance).ToDoubleFromInvariant

            Dim Tmin, Tmax As Double

            Tmax = 10000.0#
            Tmin = 20.0#

            If Tref = 0.0# Then Tref = 298.15

            Ki = PP.RET_VPVAP(Tref).MultiplyConstY(1 / P)

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))

            IObj?.Paragraphs.Add(String.Format("Pressure: {0} Pa", P))
            IObj?.Paragraphs.Add(String.Format("Enthalpy: {0} kJ/kg", H))
            IObj?.Paragraphs.Add(String.Format("Compounds: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Initial estimate for T: {0} K", T))

            'calculate dew point and boiling point

            IObj?.Paragraphs.Add(String.Format("Calculating Dew and Bubble points..."))

            Dim alreadymt As Boolean = False

            If Settings.EnableParallelProcessing And Not DisableParallelCalcs Then

                Dim task1 = TaskHelper.Run(Sub()
                                               Dim ErrRes1 = Herror("PV", 0, P, Vz, PP, False, Nothing)
                                               Hb = ErrRes1(0)
                                               Tb = ErrRes1(1)
                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                Dim task2 = TaskHelper.Run(Sub()
                                               Dim ErrRes2 = Herror("PV", 1, P, Vz, PP, False, Nothing)
                                               Hd = ErrRes2(0)
                                               Td = ErrRes2(1)
                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                Task.WaitAll(task1, task2)

            Else

                IObj?.SetCurrent()
                ErrRes = Herror("PV", 0, P, Vz, PP, False, Nothing)
                Hb = ErrRes(0)
                Tb = ErrRes(1)
                IObj?.SetCurrent()
                ErrRes = Herror("PV", 1, P, Vz, PP, False, Nothing)
                Hd = ErrRes(0)
                Td = ErrRes(1)

            End If

            IObj?.Paragraphs.Add(String.Format("Calculated Bubble Temperature: {0} K", Tb))

            IObj?.Paragraphs.Add(String.Format("Calculated Dew Temperature: {0} K", Td))

            IObj?.Paragraphs.Add(String.Format("Bubble Point Enthalpy Error (Spec - Calculated): {0}", Hb))

            IObj?.Paragraphs.Add(String.Format("Dew Point Enthalpy Error (Spec - Calculated): {0}", Hd))

            Dim herrfunc As Object

            If Hb > 0 And Hd < 0 Then

                IObj?.Paragraphs.Add(String.Format("Enthalpy at Bubble Point is lower than spec. Requires partial evaporation."))

                'specified enthalpy requires partial evaporation 
                'calculate vapour fraction

                Dim H1, H2, V1, V2 As Double
                ecount = 0
                V = 0
                Dim hres = PerformHeuristicsTest(Vz, T, P, PP)
                If hres.SolidPhase Then V = 0.5
                H1 = Hb
                'the enthalpy error falls from Hb > 0 at V = 0 to Hd < 0 at V = 1: Vlo and Vhi keep the
                'interval that holds its root, used once a secant step has gone past an end of [0, 1]
                Dim Vlo As Double = 0.0, Vhi As Double = 1.0
                Dim bracketed As Boolean = False
                Do

                    ecount += 1
                    V1 = V
                    If V1 < 1 Then
                        V2 = V1 + 0.01
                    Else
                        V2 = V1 - 0.01
                    End If
                    'inside the interval the derivative is taken inside it too (no vapour fraction above 1)
                    If bracketed Then V2 = If(Vhi - V1 >= V1 - Vlo, V1 + 0.5 * Math.Min(0.02, Vhi - V1), V1 - 0.5 * Math.Min(0.02, V1 - Vlo))
                    IObj?.SetCurrent()
                    herrfunc = Herror("PV", V2, P, Vz, PP, True, Ki)
                    H2 = herrfunc(0)
                    Vy = herrfunc(4)
                    Vx1 = herrfunc(5)
                    Ki = Vy.DivideY(Vx1)
                    V = V1 + (V2 - V1) * (0 - H1) / (H2 - H1)
                    If bracketed AndAlso Not (V > Vlo AndAlso V < Vhi) Then V = 0.5 * (Vlo + Vhi)
                    If V < 0 Then V = 0.0#
                    If V > 1 Then V = 1.0#
                    IObj?.Paragraphs.Add(String.Format("Updated Vapor Fraction estimate: {0}", V))
                    IObj?.SetCurrent()
                    resultFlash = Herror("PV", V, P, Vz, PP, True, Ki)
                    H1 = resultFlash(0)
                    If (V = 1.0 Or V = 0.0) And Math.Abs(H1) < 0.01 Then Exit Do
                    If H1 > 0 Then Vlo = Math.Max(Vlo, V) Else Vhi = Math.Min(Vhi, V)
                    If Not bracketed AndAlso (V = 1.0 Or V = 0.0) Then
                        'The secant step went past an end of [0, 1] and the enthalpy is not met there: the
                        'enthalpy is far from linear in V when a light end boils off first. From here on the
                        'steps stay inside the interval that holds the root, starting from its middle.
                        bracketed = True
                        V = 0.5 * (Vlo + Vhi)
                        IObj?.SetCurrent()
                        resultFlash = Herror("PV", V, P, Vz, PP, True, Ki)
                        H1 = resultFlash(0)
                        If H1 > 0 Then Vlo = Math.Max(Vlo, V) Else Vhi = Math.Min(Vhi, V)
                    End If
                    'an interval that closes on a jump of the enthalpy holds no root: the bubble and dew points
                    'were no pair of this feed
                    If bracketed AndAlso Vhi - Vlo < 0.000001 AndAlso Math.Abs(H1) > 0.01 Then
                        Throw New Exception(L10n.T("PH Flash [NL]: Invalid result: the enthalpy isn't met at any vapour fraction between the bubble and dew points (P = {0} Pa).", P))
                    End If
                    IObj?.Paragraphs.Add(String.Format("Enthalpy Error (Spec - Calculated): {0}", H1))
                Loop Until Abs(H1) < itol Or ecount > maxitEXT

                T = resultFlash(1)

                If T <= Tmin Or T >= Tmax Or ecount > maxitEXT Then
                    Dim ex As New Exception(L10n.T("PH Flash [NL]: Invalid result: Temperature did not converge.{0}", String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", T.ToString("N2"), P.ToString("N2"), Vz.ToArrayString())))
                    ex.Data.Add("DetailedDescription", L10n.T("The Flash Algorithm was unable to converge to a solution."))
                    ex.Data.Add("UserAction", L10n.T("Try another Property Package and/or Flash Algorithm."))
                    Throw ex
                End If

            ElseIf Hd > 0 Then

                IObj?.Paragraphs.Add(String.Format("Spec Enthalpy is higher than the calculated one at Dew Point. Single Vapor Phase detected."))

                'only gas phase
                'calculate temperature

                Dim H1, H2, T1, T2 As Double
                ecount = 0
                T = Td
                H1 = Hd
                Do
                    ecount += 1
                    T1 = T
                    T2 = T1 + 1
                    IObj?.SetCurrent()
                    H2 = Hf - PP.DW_CalcEnthalpy(Vz, T2, P, State.Vapor)
                    T = T1 + (T2 - T1) * (0 - H1) / (H2 - H1)
                    If T < 0 Then
                        Throw New Exception(L10n.T("PH Flash [NL]: Invalid result: Temperature did not converge.{0}", String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", T.ToString("N2"), P.ToString("N2"), Vz.ToArrayString())))
                    End If
                    IObj?.Paragraphs.Add(String.Format("Updated Temperature estimate: {0} K", T))
                    IObj?.SetCurrent()
                    H1 = Hf - PP.DW_CalcEnthalpy(Vz, T, P, State.Vapor)
                    IObj?.Paragraphs.Add(String.Format("Enthalpy Error (Spec - Calculated): {0}", H1))
                Loop Until Abs(H1) < itol Or ecount > maxitEXT

                L1 = 0
                V = 1
                Vy = Vz.Clone
                Vx1 = Vz.Clone
                L1 = 0
                For i = 0 To n
                    Ki(i) = 1
                Next

                If T <= Tmin Or T >= Tmax Or ecount > maxitEXT Then
                    Dim ex As New Exception(L10n.T("PH Flash [NL]: Invalid result: Temperature did not converge.{0}", String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", T.ToString("N2"), P.ToString("N2"), Vz.ToArrayString())))
                    ex.Data.Add("DetailedDescription", L10n.T("The Flash Algorithm was unable to converge to a solution."))
                    ex.Data.Add("UserAction", L10n.T("Try another Property Package and/or Flash Algorithm."))
                    Throw ex
                End If

            Else

                IObj?.Paragraphs.Add(String.Format("Spec Enthalpy is lower than the calculated one at Bubble Point. Liquid Phase detected."))

                'specified enthalpy requires pure liquid 
                'calculate temperature

                Dim H1, H2, T1, T2 As Double
                ecount = 0
                Dim hres = PerformHeuristicsTest(Vz, Tref, P, PP)
                If hres.SolidPhase Then
                    'the error at the start temperature: Hb belongs to the bubble point
                    T = Tref
                    IObj?.SetCurrent()
                    H1 = Herror("PT", T, P, Vz, PP, False, Nothing)(0)
                Else
                    T = Tb
                    H1 = Hb
                End If
                'The temperatures where the error is positive (too cold) and negative (too hot). The answer can sit
                'a few hundredths of a kelvin below the bubble point, where the enthalpy jumps: a secant step over
                'the jump lands on the two-phase side and the next one comes back, so the steps that leave the
                'bracket bisect it instead.
                Dim Tlo As Double = Double.NaN, Thi As Double = Double.NaN
                If H1 > 0 Then Tlo = T Else Thi = T
                Do
                    ecount += 1
                    T1 = T
                    T2 = T1 - 1
                    IObj?.SetCurrent()
                    herrfunc = Herror("PT", T2, P, Vz, PP, True, Ki)
                    H2 = herrfunc(0)
                    Vy = herrfunc(4)
                    Vx1 = herrfunc(5)
                    Ki = Vy.DivideY(Vx1)
                    If H2 > 0 Then
                        If Double.IsNaN(Tlo) OrElse T2 > Tlo Then Tlo = T2
                    ElseIf H2 < 0 Then
                        If Double.IsNaN(Thi) OrElse T2 < Thi Then Thi = T2
                    End If
                    T = T1 + (T2 - T1) * (0 - H1) / (H2 - H1)
                    If Not Double.IsNaN(Tlo) AndAlso Not Double.IsNaN(Thi) AndAlso Tlo < Thi AndAlso
                        (Double.IsNaN(T) OrElse T <= Tlo OrElse T >= Thi) Then
                        T = 0.5 * (Tlo + Thi)
                    End If
                    If T < 0 Then
                        Throw New Exception(L10n.T("PH Flash [NL]: Invalid result: Temperature did not converge.{0}", String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", T.ToString("N2"), P.ToString("N2"), Vz.ToArrayString())))
                    End If
                    IObj?.Paragraphs.Add(String.Format("Updated Temperature estimate: {0} K", T))
                    IObj?.SetCurrent()
                    resultFlash = Herror("PT", T, P, Vz, PP, True, Ki)
                    H1 = resultFlash(0)
                    If H1 > 0 Then
                        If Double.IsNaN(Tlo) OrElse T > Tlo Then Tlo = T
                    ElseIf H1 < 0 Then
                        If Double.IsNaN(Thi) OrElse T < Thi Then Thi = T
                    End If
                    IObj?.Paragraphs.Add(String.Format("Enthalpy Error (Spec - Calculated): {0}", H1))
                Loop Until Abs(H1) < itol Or ecount > maxitEXT

                If T <= Tmin Or T >= Tmax Or ecount > maxitEXT Then
                    Dim ex As New Exception(L10n.T("PH Flash [NL]: Invalid result: Temperature did not converge.{0}", String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", T.ToString("N2"), P.ToString("N2"), Vz.ToArrayString())))
                    ex.Data.Add("DetailedDescription", L10n.T("The Flash Algorithm was unable to converge to a solution."))
                    ex.Data.Add("UserAction", L10n.T("Try another Property Package and/or Flash Algorithm."))
                    Throw ex
                End If

            End If

            If V > 0 And V < 1 Then

                'partial vaporization.
                Dim tmp As Object
                Dim hres = PerformHeuristicsTest(Vz, T, P, PP)
                Dim totalsolids = PP.EffectiveForcedSolids(Vz).Count
                For Each cp In PP.DW_GetConstantProperties()
                    totalsolids += Convert.ToInt32(cp.IsSolid)
                Next
                If hres.SolidPhase And CalledFromSLE Then
                    tmp = New NestedLoopsSLE().Flash_PV(Vz, P, V, 0.0, PP, ReuseKI, Ki)
                ElseIf hres.SolidPhase And Not totalsolids > 0 Then
                    'the flash the enthalpy loop converged with, so the solid phase is kept
                    tmp = New NestedLoopsSLE().Flash_PV(Vz, P, V, T, PP, False, Nothing)
                Else
                    tmp = Me.Flash_PV(Vz, P, V, 0.0#, PP, ReuseKI, Ki)
                End If
                L1 = tmp(0)
                V = tmp(1)
                Vx1 = tmp(2)
                Vy = tmp(3)
                T = tmp(4)
                L2 = tmp(7)
                Vx2 = tmp(8)
                Sx = tmp(9)
                Vs = tmp(10)

            Else

                If PTFlashFunction IsNot Nothing Then
                    Dim tmp = PTFlashFunction.Invoke(Vz, P, T, PP, ReuseKI, Ki)
                    L1 = tmp(0)
                    V = tmp(1)
                    Vx1 = tmp(2)
                    Vy = tmp(3)
                    ecount = tmp(4)
                    L2 = tmp(5)
                    Vx2 = tmp(6)
                    Sx = tmp(7)
                    Vs = tmp(8)
                Else
                    Dim tmp = Me.Flash_PT(Vz, P, T, PP, ReuseKI, Ki)
                    L1 = tmp(0)
                    V = tmp(1)
                    Vx1 = tmp(2)
                    Vy = tmp(3)
                    ecount = tmp(4)
                    L2 = tmp(5)
                    Vx2 = tmp(6)
                    Sx = tmp(7)
                    Vs = tmp(8)
                End If

            End If

            For i = 0 To n
                Ki(i) = Vy(i) / Vx1(i)
            Next

            IObj?.Paragraphs.Add(String.Format("Final converged value for T: {0} K", T))

            d2 = Date.Now

            dt = d2 - d1

            WriteDebugInfo("PH Flash [NL]: Converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms")

            IObj?.Paragraphs.Add("The algorithm converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")

            IObj?.Close()

            If SharedClasses.AI.ConvergenceAssistant.Manager IsNot Nothing Then
                DWSIM.SharedClasses.AI.ConvergenceAssistant.Manager?.StoreData(
                        New AI.ConvergenceAssistant.Classes.ConvergenceHelperTrainingData With {
                        .CompoundNames = PP.RET_VNAMES(), .ModelName = PP.ComponentName, .NumberOfCompounds = Ki.Count,
                        .Temperature = T.ToString("F4", CultureInfo.InvariantCulture),
                        .Pressure = P.ToString("F4", CultureInfo.InvariantCulture),
                        .MassEnthalpy = H.ToString("F4", CultureInfo.InvariantCulture),
                        .VaporMolarFraction = V.ToString("F4", CultureInfo.InvariantCulture),
                        .Liquid1MolarFlows = Vx1.MultiplyConstY(L1).ToString("F4"),
                        .VaporMolarFlows = Vy.MultiplyConstY(V).ToString("F4"),
                        .KValuesVL1 = Ki.ToString("F4"),
                        .MixtureMolarFlows = Vz.ToString("F4"),
                        .RequestType = Interfaces.ConvergenceHelperRequestType.PHFlash})
            End If

            Return New Object() {L1, V, Vx1, Vy, T, ecount, Ki, L2, Vx2, Sx, Vs}

        End Function

        Public Function Flash_PS_1(ByVal Vz As Double(), ByVal P As Double, ByVal S As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PS", Name & " (PS Flash - Fast Mode)", "Pressure-Entropy Flash Algorithm Routine (Fast Mode)")

            IObj?.Paragraphs.Add("The PS Flash in fast mode uses two nested loops (hence the name) to calculate temperature and phase distribution. 
                                    The external one converges the temperature, while the internal one finds the phase distribution for the current temperature estimate in the external loop.
                                    The algorithm converges when the calculated overall entropy for the tentative phase distribution and temperature matches the specified one.")

            IObj?.SetCurrent()

            Dim i, j, n, ecount As Integer
            Dim d1, d2 As Date, dt As TimeSpan
            Dim L1, L2, V, T, Pf, Sx As Double

            d1 = Date.Now

            n = Vz.Length - 1

            PP = PP
            Sf = S
            Pf = P

            Dim Vn(n) As String, Vx1(n), Vx2(n), Vy(n), Vs(n), Ki(n), Ki_ant(n), fi(n) As Double

            Vn = PP.RET_VNAMES()
            fi = Vz.Clone

            Dim maxitINT As Integer = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Maximum_Number_Of_Internal_Iterations)
            Dim maxitEXT As Integer = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Maximum_Number_Of_External_Iterations)
            Dim tolINT As Double = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Internal_Loop_Tolerance).ToDoubleFromInvariant
            Dim tolEXT As Double = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_External_Loop_Tolerance).ToDoubleFromInvariant

            Dim Tmin, Tmax, epsilon(4), maxDT As Double

            Tmax = 10000.0#
            Tmin = 20.0#
            maxDT = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_MaximumTemperatureChange).ToDoubleFromInvariant

            epsilon(0) = 1
            epsilon(1) = 0.1
            epsilon(2) = 0.01

            Dim fx, fx1, fx2, fx_ant, dfdx, x1, x0, dx As Double

            Dim cnt As Integer

            If Tref = 0 Then Tref = 298.15

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))

            IObj?.Paragraphs.Add(String.Format("Pressure: {0} Pa", P))
            IObj?.Paragraphs.Add(String.Format("Entropy: {0} kJ/kg", S))
            IObj?.Paragraphs.Add(String.Format("Compounds: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Initial estimate for T: {0} K", Tref))

            ' Single robust temperature loop (mirrors the fixed Flash_PH_1). Near a phase boundary the
            ' entropy-vs-T curve has a kink, and a plain Newton step over the fast central difference
            ' can jump to a spurious branch. For a compressor the isentropic outlet enthalpy - and so
            ' the shaft power - is read off this flash, so that branch jump makes the power lurch
            ' across tiny feed changes. Track a sign bracket, reject a non-physical derivative, and
            ' finish on a bisection so the flash stays on the physical branch.
            cnt = 0
            x1 = Tref

            Dim Ki_est As Double() = Nothing
            Dim signChanges As Integer = 0

            Dim T_bracket_pos As Double = Double.NaN  ' T where fx > 0 (T too low)
            Dim T_bracket_neg As Double = Double.NaN  ' T where fx < 0 (T too high)
            Dim fx_bracket_pos As Double = Double.NaN
            Dim fx_bracket_neg As Double = Double.NaN

            Dim serrobj As Object

            Do

                IObj?.SetCurrent()

                Dim IObj2 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                Inspector.Host.CheckAndAdd(IObj2, "", "Flash_PS", "PS Flash Newton Iteration", "Pressure-Entropy Flash Algorithm (Fast Mode) Convergence Iteration Step")

                IObj2?.Paragraphs.Add(String.Format("This is the Newton convergence loop iteration #{0}. DWSIM will use the current value of T to calculate the phase distribution by calling the Flash_PT routine.", cnt))

                fx_ant = fx

                IObj2?.SetCurrent()
                serrobj = Serror("PT", x1, P, Vz, PP, Ki_est IsNot Nothing, Ki_est)
                fx = serrobj(0)

                ' Extract Ki from the result for reuse in the next iteration
                Dim Vy_tmp = DirectCast(serrobj(4), Double())
                Dim Vx1_tmp = DirectCast(serrobj(5), Double())
                Ki_est = New Double(n) {}
                For i = 0 To n
                    If Vx1_tmp(i) > 1.0E-20 Then
                        Ki_est(i) = Vy_tmp(i) / Vx1_tmp(i)
                    Else
                        Ki_est(i) = 1.0
                    End If
                Next

                IObj2?.Paragraphs.Add(String.Format("Current Entropy error: {0}", fx))

                If Double.IsNaN(fx) Then
                    IObj2?.Close()
                    Dim ex As New Exception(L10n.T("PS Flash [NL]: Invalid result: Temperature did not converge.{0}", String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", x1.ToString("N2"), P.ToString("N2"), Vz.ToArrayString())))
                    ex.Data.Add("DetailedDescription", L10n.T("The Flash Algorithm was unable to converge to a solution."))
                    ex.Data.Add("UserAction", L10n.T("Try another Property Package and/or Flash Algorithm."))
                    Throw ex
                End If

                ' Keep the tightest sign bracket seen
                If fx > 0 Then
                    If Double.IsNaN(T_bracket_pos) OrElse Math.Abs(fx) < Math.Abs(fx_bracket_pos) Then
                        T_bracket_pos = x1
                        fx_bracket_pos = fx
                    End If
                ElseIf fx < 0 Then
                    If Double.IsNaN(T_bracket_neg) OrElse Math.Abs(fx) < Math.Abs(fx_bracket_neg) Then
                        T_bracket_neg = x1
                        fx_bracket_neg = fx
                    End If
                End If

                If Abs(fx) <= tolEXT Then Exit Do

                If cnt > 0 AndAlso Math.Sign(fx) <> Math.Sign(fx_ant) Then
                    signChanges += 1
                End If

                ' Oscillation fallback: Brent on the bracket, or hand off to the rigorous mode
                If signChanges >= 3 Then
                    If Not Double.IsNaN(T_bracket_pos) AndAlso Not Double.IsNaN(T_bracket_neg) Then
                        Dim bmin As New Brent
                        Dim Kbrent = Ki_est
                        Dim Ta = Math.Min(T_bracket_pos, T_bracket_neg)
                        Dim Tb = Math.Max(T_bracket_pos, T_bracket_neg)
                        x1 = bmin.BrentOpt2(Ta, Tb, 100, tolEXT, maxitEXT,
                            Function(tval)
                                Return Serror("PT", tval, P, Vz, PP, Kbrent IsNot Nothing, Kbrent)(0)
                            End Function)
                        Exit Do
                    Else
                        IObj2?.Close()
                        IObj?.Close()
                        Return Flash_PS_2(Vz, P, S, x1, PP, ReuseKI, PrevKi)
                    End If
                End If

                ' Central-difference derivative over a coarse step, as in Flash_PH_1. A one-sided or
                ' secant slope is unreliable across the vaporization front and points the step at a
                ' spurious branch; averaging a step on each side over a coarse interval tracks the
                ' real local slope.
                Dim eps_fd As Double = Math.Max(0.1, Math.Min(1.0, x1 * 0.002))
                IObj2?.SetCurrent()
                Dim fxp As Double = Serror("PT", x1 + eps_fd, P, Vz, PP, Ki_est IsNot Nothing, Ki_est)(0)
                Dim fxm As Double = Serror("PT", x1 - eps_fd, P, Vz, PP, Ki_est IsNot Nothing, Ki_est)(0)
                dfdx = (fxp - fxm) / (2.0 * eps_fd)

                If Math.Abs(dfdx) < 1.0E-20 Then
                    dfdx = -Math.Sign(fx) * 1.0E-20
                End If

                ' dS/dT is physically positive (Cp > 0), so d(Sspec - Scalc)/dT is negative. A
                ' non-negative estimate is two-phase flash noise near the vaporization front and would
                ' drive the step the wrong way (up into a spurious branch). Reject it and step a
                ' bounded amount in the correct direction (fx > 0 means T too low), which builds a
                ' bracket for the bisection safeguard to finish on.
                If dfdx >= 0.0 Then
                    dx = -Math.Sign(fx) * maxDT
                Else
                    dx = fx / dfdx
                    If Abs(dx) > maxDT Then dx = maxDT * Sign(dx)
                End If

                x1 = x1 - dx

                If x1 < Tmin Then x1 = Tmin + (Tref - Tmin) * 0.1
                If x1 > Tmax Then x1 = Tmax - (Tmax - Tref) * 0.1

                ' If a bracket exists and the step went outside it, bisect instead (safer)
                If Not Double.IsNaN(T_bracket_pos) AndAlso Not Double.IsNaN(T_bracket_neg) Then
                    Dim bracketLo = Math.Min(T_bracket_pos, T_bracket_neg)
                    Dim bracketHi = Math.Max(T_bracket_pos, T_bracket_neg)
                    If x1 < bracketLo OrElse x1 > bracketHi Then
                        x1 = (bracketLo + bracketHi) / 2.0
                    End If
                End If

                IObj2?.Paragraphs.Add(String.Format("Updated Temperature estimate: {0} K", x1))

                cnt += 1

                IObj2?.Close()

            Loop Until cnt > maxitEXT Or Double.IsNaN(x1)

            IObj?.Paragraphs.Add(String.Format("The PS Flash algorithm converged in {0} iterations. Final Temperature value: {1} K", cnt, x1))

            T = x1

            IObj?.Close()

            Dim notConverged As Boolean = Double.IsNaN(T) OrElse T <= Tmin OrElse T >= Tmax OrElse cnt > maxitEXT
            Dim haveBracket As Boolean = Not Double.IsNaN(T_bracket_pos) AndAlso Not Double.IsNaN(T_bracket_neg)

            ' Ran out of iterations but the root is bracketed: S(T) is monotonic, so bisect the bracket
            ' to finish rather than hand off to the rigorous mode, whose bubble/dew phase test is
            ' itself unreliable at these conditions and can return a spurious temperature far from spec.
            If notConverged AndAlso haveBracket Then
                Dim lo As Double = Math.Min(T_bracket_pos, T_bracket_neg)
                Dim hi As Double = Math.Max(T_bracket_pos, T_bracket_neg)
                Dim flo As Double = Serror("PT", lo, P, Vz, PP, Ki_est IsNot Nothing, Ki_est)(0)
                Dim bcnt As Integer = 0
                Do
                    Dim mid As Double = (lo + hi) / 2.0
                    Dim fmid As Double = Serror("PT", mid, P, Vz, PP, Ki_est IsNot Nothing, Ki_est)(0)
                    If Double.IsNaN(fmid) Then Exit Do
                    If Math.Abs(fmid) <= tolEXT OrElse (hi - lo) < 0.0005 Then
                        lo = mid : hi = mid : Exit Do
                    End If
                    If Math.Sign(fmid) = Math.Sign(flo) Then
                        lo = mid : flo = fmid
                    Else
                        hi = mid
                    End If
                    bcnt += 1
                Loop Until bcnt > 200
                T = (lo + hi) / 2.0
                notConverged = Double.IsNaN(T) OrElse T <= Tmin OrElse T >= Tmax
            End If

            If notConverged Then
                WriteDebugInfo("PS Flash [NL]: Didn't converge in fast mode. Switching to rigorous...")
                Return Flash_PS_2(Vz, P, S, Tref, PP, ReuseKI, PrevKi)
            End If

            If PTFlashFunction IsNot Nothing Then
                Dim tmp = PTFlashFunction.Invoke(Vz, P, T, PP, ReuseKI, Ki)
                L1 = tmp(0)
                V = tmp(1)
                Vx1 = tmp(2)
                Vy = tmp(3)
                ecount = tmp(4)
                L2 = tmp(5)
                Vx2 = tmp(6)
                Sx = tmp(7)
                Vs = tmp(8)
            Else
                Dim tmp = Me.Flash_PT(Vz, P, T, PP, ReuseKI, Ki)
                L1 = tmp(0)
                V = tmp(1)
                Vx1 = tmp(2)
                Vy = tmp(3)
                ecount = tmp(4)
                L2 = tmp(5)
                Vx2 = tmp(6)
                Sx = tmp(7)
                Vs = tmp(8)
            End If
            For i = 0 To n
                Ki(i) = Vy(i) / Vx1(i)
            Next

            d2 = Date.Now

            dt = d2 - d1

            WriteDebugInfo("PS Flash [NL]: Converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")

            IObj?.Paragraphs.Add("The algorithm converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")

            IObj?.Close()

            If SharedClasses.AI.ConvergenceAssistant.Manager IsNot Nothing Then
                DWSIM.SharedClasses.AI.ConvergenceAssistant.Manager?.StoreData(
                        New AI.ConvergenceAssistant.Classes.ConvergenceHelperTrainingData With {
                        .CompoundNames = PP.RET_VNAMES(), .ModelName = PP.ComponentName, .NumberOfCompounds = Ki.Count,
                        .Temperature = T.ToString("F4", CultureInfo.InvariantCulture),
                        .Pressure = P.ToString("F4", CultureInfo.InvariantCulture),
                        .MassEntropy = S.ToString("F4", CultureInfo.InvariantCulture),
                        .VaporMolarFraction = V.ToString("F4", CultureInfo.InvariantCulture),
                        .Liquid1MolarFlows = Vx1.MultiplyConstY(L1).ToString("F4"),
                        .VaporMolarFlows = Vy.MultiplyConstY(V).ToString("F4"),
                        .KValuesVL1 = Ki.ToString("F4"),
                        .MixtureMolarFlows = Vz.ToString("F4"),
                        .RequestType = Interfaces.ConvergenceHelperRequestType.PSFlash})
            End If

            Return New Object() {L1, V, Vx1, Vy, T, ecount, Ki, L2, Vx2, Sx, Vs}

        End Function

        Public Function Flash_PS_2(ByVal Vz As Double(), ByVal P As Double, ByVal S As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PS", Name & " (PS Flash - Normal Mode)", "Pressure-Entropy Flash Algorithm Routine (Normal Mode)")

            IObj?.Paragraphs.Add("The PS Flash in normal mode calculates the entropy at mixture bubble and dew points, in order to determine the state of the mixture. 
                                  It then converges the temperature or vapor fraction depending on the estimated state.")

            IObj?.SetCurrent()

            Dim doparallel As Boolean = Settings.EnableParallelProcessing

            Dim i, n, ecount As Integer
            Dim d1, d2 As Date, dt As TimeSpan
            Dim L1, L2, V, T, Pf, Sx As Double

            Dim resultFlash As Object
            Dim Tb, Td, Sb, Sd As Double
            Dim ErrRes As Object

            d1 = Date.Now

            n = Vz.Length - 1

            Sf = S
            Pf = P

            Dim Vn(n) As String, Vx1(n), Vx2(n), Vy(n), Vs(n), Ki(n), Ki_ant(n), fi(n) As Double

            Vn = PP.RET_VNAMES()
            fi = Vz.Clone

            Dim maxitINT As Integer = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Maximum_Number_Of_Internal_Iterations)
            Dim maxitEXT As Integer = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Maximum_Number_Of_External_Iterations)
            Dim tolINT As Double = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_Internal_Loop_Tolerance).ToDoubleFromInvariant
            Dim tolEXT As Double = Me.FlashSettings(Interfaces.Enums.FlashSetting.PHFlash_External_Loop_Tolerance).ToDoubleFromInvariant

            Dim Tmin, Tmax As Double

            Tmax = 10000.0#
            Tmin = 20.0#

            If Tref = 0.0# Then Tref = 298.15

            Ki = PP.RET_VPVAP(Tref).MultiplyConstY(1 / P)

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))

            IObj?.Paragraphs.Add(String.Format("Pressure: {0} Pa", P))
            IObj?.Paragraphs.Add(String.Format("Entropy: {0} kJ/kg", S))
            IObj?.Paragraphs.Add(String.Format("Compounds: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Initial estimate for T: {0} K", T))

            'calculate dew point and boiling point

            IObj?.Paragraphs.Add(String.Format("Calculating Dew and Bubble points..."))

            Dim alreadymt As Boolean = False

            If Settings.EnableParallelProcessing Then

                Dim task1 = TaskHelper.Run(Sub()
                                               Dim ErrRes1 = Serror("PV", 0, P, Vz, PP, False, Nothing)
                                               Sb = ErrRes1(0)
                                               Tb = ErrRes1(1)
                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                Dim task2 = TaskHelper.Run(Sub()
                                               Dim ErrRes2 = Serror("PV", 1, P, Vz, PP, False, Nothing)
                                               Sd = ErrRes2(0)
                                               Td = ErrRes2(1)
                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                Task.WaitAll(task1, task2)

            Else
                IObj?.SetCurrent()
                ErrRes = Serror("PV", 0, P, Vz, PP, False, Nothing)
                Sb = ErrRes(0)
                Tb = ErrRes(1)
                IObj?.SetCurrent()
                ErrRes = Serror("PV", 1, P, Vz, PP, False, Nothing)
                Sd = ErrRes(0)
                Td = ErrRes(1)
            End If

            Dim S1, S2, T1, T2, V1, V2 As Double

            IObj?.Paragraphs.Add(String.Format("Calculated Bubble Temperature: {0} K", Tb))

            IObj?.Paragraphs.Add(String.Format("Calculated Dew Temperature: {0} K", Td))

            IObj?.Paragraphs.Add(String.Format("Bubble Point Entropy Error (Spec - Calculated): {0}", Sb))

            IObj?.Paragraphs.Add(String.Format("Dew Point Entropy Error (Spec - Calculated): {0}", Sd))

            Dim serrfunc As Object

            If Sb > 0 And Sd < 0 Then

                IObj?.Paragraphs.Add(String.Format("Entropy at Bubble Point is lower than spec. Requires partial evaporation."))

                'specified entropy requires partial evaporation 
                'calculate vapour fraction

                ecount = 0
                V = 0
                S1 = Sb
                'the entropy error falls from Sb > 0 at V = 0 to Sd < 0 at V = 1: Vlo and Vhi keep the
                'interval that holds its root, used once a secant step has gone past an end of [0, 1]
                Dim Vlo As Double = 0.0, Vhi As Double = 1.0
                Dim bracketed As Boolean = False
                Do
                    ecount += 1
                    V1 = V
                    If V1 < 1 Then
                        V2 = V1 + 0.01
                    Else
                        V2 = V1 - 0.01
                    End If
                    'inside the interval the derivative is taken inside it too (no vapour fraction above 1)
                    If bracketed Then V2 = If(Vhi - V1 >= V1 - Vlo, V1 + 0.5 * Math.Min(0.02, Vhi - V1), V1 - 0.5 * Math.Min(0.02, V1 - Vlo))

                    IObj?.SetCurrent()
                    serrfunc = Serror("PV", V2, P, Vz, PP, True, Ki)
                    S2 = serrfunc(0)
                    Vy = serrfunc(4)
                    Vx1 = serrfunc(5)
                    Ki = Vy.DivideY(Vx1)
                    V = V1 + (V2 - V1) * (0 - S1) / (S2 - S1)
                    If bracketed AndAlso Not (V > Vlo AndAlso V < Vhi) Then V = 0.5 * (Vlo + Vhi)
                    If V < 0 Then V = 0
                    If V > 1 Then V = 1
                    IObj?.Paragraphs.Add(String.Format("Updated Vapor Fraction estimate: {0}", V))
                    IObj?.SetCurrent()
                    resultFlash = Serror("PV", V, P, Vz, PP, True, Ki)
                    S1 = resultFlash(0)
                    If (V = 1.0 Or V = 0.0) And Math.Abs(S1) < 0.01 Then Exit Do
                    If S1 > 0 Then Vlo = Math.Max(Vlo, V) Else Vhi = Math.Min(Vhi, V)
                    If Not bracketed AndAlso (V = 1.0 Or V = 0.0) Then
                        'The secant step went past an end of [0, 1] and the entropy is not met there: the
                        'entropy is far from linear in V when a light end boils off first. From here on the
                        'steps stay inside the interval that holds the root, starting from its middle.
                        bracketed = True
                        V = 0.5 * (Vlo + Vhi)
                        IObj?.SetCurrent()
                        resultFlash = Serror("PV", V, P, Vz, PP, True, Ki)
                        S1 = resultFlash(0)
                        If S1 > 0 Then Vlo = Math.Max(Vlo, V) Else Vhi = Math.Min(Vhi, V)
                    End If
                    'an interval that closes on a jump of the entropy holds no root: the bubble and dew points
                    'were no pair of this feed
                    If bracketed AndAlso Vhi - Vlo < 0.000001 AndAlso Math.Abs(S1) > 0.01 Then
                        Throw New Exception(L10n.T("PS Flash [NL]: Invalid result: the entropy isn't met at any vapour fraction between the bubble and dew points (P = {0} Pa).", P))
                    End If
                    IObj?.Paragraphs.Add(String.Format("Entropy Error (Spec - Calculated): {0}", S1))
                Loop Until Abs(S1) < itol Or ecount > maxitEXT

                T = resultFlash(1)

            ElseIf Sd > 0 Then

                IObj?.Paragraphs.Add(String.Format("Spec Entropy is higher than the calculated one at Dew Point. Single Vapor Phase detected."))

                'only gas phase
                'calculate temperature

                ecount = 0
                T = Td
                S1 = Sd
                Do
                    ecount += 1
                    T1 = T
                    T2 = T1 + 1
                    IObj?.SetCurrent()
                    S2 = Sf - PP.DW_CalcEntropy(Vz, T2, P, State.Vapor)
                    T = T1 + (T2 - T1) * (0 - S1) / (S2 - S1)
                    If T < 0 Then
                        Throw New Exception(L10n.T("PS Flash [NL]: Invalid result: Temperature did not converge.{0}", String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", T.ToString("N2"), P.ToString("N2"), Vz.ToArrayString())))
                    End If
                    IObj?.Paragraphs.Add(String.Format("Updated Temperature estimate: {0} K", T))
                    IObj?.SetCurrent()
                    S1 = Sf - PP.DW_CalcEntropy(Vz, T, P, State.Vapor)
                    IObj?.Paragraphs.Add(String.Format("Entropy Error (Spec - Calculated): {0}", S1))
                Loop Until Abs(S1) < itol Or ecount > maxitEXT

                L1 = 0
                V = 1
                Vy = Vz.Clone
                Vx1 = Vz.Clone
                L1 = 0
                For i = 0 To n
                    Ki(i) = 1
                Next

                If T <= Tmin Or T >= Tmax Then
                    Dim ex As New Exception(L10n.T("PS Flash [NL]: Invalid result: Temperature did not converge.{0}", String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", T.ToString("N2"), P.ToString("N2"), Vz.ToArrayString())))
                    ex.Data.Add("DetailedDescription", L10n.T("The Flash Algorithm was unable to converge to a solution."))
                    ex.Data.Add("UserAction", L10n.T("Try another Property Package and/or Flash Algorithm."))
                    Throw ex
                End If

            Else

                IObj?.Paragraphs.Add(String.Format("Spec Entropy is lower than the calculated one at Bubble Point. Liquid Phase detected."))

                'specified enthalpy requires pure liquid 
                'calculate temperature

                ecount = 0
                T = Tb
                S1 = Sb
                Do
                    ecount += 1
                    T1 = T
                    T2 = T1 - 1
                    IObj?.SetCurrent()
                    serrfunc = Serror("PT", T2, P, Vz, PP, True, Ki)
                    S2 = serrfunc(0)
                    Vy = serrfunc(4)
                    Vx1 = serrfunc(5)
                    Ki = Vy.DivideY(Vx1)
                    T = T1 + (T2 - T1) * (0 - S1) / (S2 - S1)
                    If T < 0 Then
                        Throw New Exception(L10n.T("PS Flash [NL]: Invalid result: Temperature did not converge.{0}", String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", T.ToString("N2"), P.ToString("N2"), Vz.ToArrayString())))
                    End If
                    IObj?.Paragraphs.Add(String.Format("Updated Temperature estimate: {0} K", T))
                    IObj?.SetCurrent()
                    resultFlash = Serror("PT", T, P, Vz, PP, True, Ki)
                    S1 = resultFlash(0)
                    IObj?.Paragraphs.Add(String.Format("Entropy Error (Spec - Calculated): {0}", S1))
                Loop Until Abs(S1) < itol Or ecount > maxitEXT

                V = 0
                L1 = resultFlash(3)
                Vy = resultFlash(4)
                Vx1 = resultFlash(5)

                For i = 0 To n
                    Ki(i) = Vy(i) / Vx1(i)
                Next

                If T <= Tmin Or T >= Tmax Then
                    Dim ex As New Exception(L10n.T("PS Flash [NL]: Invalid result: Temperature did not converge.{0}", String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", T.ToString("N2"), P.ToString("N2"), Vz.ToArrayString())))
                    ex.Data.Add("DetailedDescription", L10n.T("The Flash Algorithm was unable to converge to a solution."))
                    ex.Data.Add("UserAction", L10n.T("Try another Property Package and/or Flash Algorithm."))
                    Throw ex
                End If

            End If

            If PTFlashFunction IsNot Nothing Then
                Dim tmp = PTFlashFunction.Invoke(Vz, P, T, PP, ReuseKI, Ki)
                L1 = tmp(0)
                V = tmp(1)
                Vx1 = tmp(2)
                Vy = tmp(3)
                ecount = tmp(4)
                L2 = tmp(5)
                Vx2 = tmp(6)
                Sx = tmp(7)
                Vs = tmp(8)
            Else
                Dim tmp = Me.Flash_PT(Vz, P, T, PP, ReuseKI, Ki)
                L1 = tmp(0)
                V = tmp(1)
                Vx1 = tmp(2)
                Vy = tmp(3)
                ecount = tmp(4)
                L2 = tmp(5)
                Vx2 = tmp(6)
                Sx = tmp(7)
                Vs = tmp(8)
            End If
            For i = 0 To n
                Ki(i) = Vy(i) / Vx1(i)
            Next

            IObj?.Paragraphs.Add(String.Format("Final converged value for T: {0} K", T))

            d2 = Date.Now

            dt = d2 - d1

            WriteDebugInfo("PS Flash [NL]: Converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")

            IObj?.Paragraphs.Add("The algorithm converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")

            IObj?.Close()

            If SharedClasses.AI.ConvergenceAssistant.Manager IsNot Nothing Then
                DWSIM.SharedClasses.AI.ConvergenceAssistant.Manager?.StoreData(
                        New AI.ConvergenceAssistant.Classes.ConvergenceHelperTrainingData With {
                        .CompoundNames = PP.RET_VNAMES(), .ModelName = PP.ComponentName, .NumberOfCompounds = Ki.Count,
                        .Temperature = T.ToString("F4", CultureInfo.InvariantCulture),
                        .Pressure = P.ToString("F4", CultureInfo.InvariantCulture),
                        .MassEntropy = S.ToString("F4", CultureInfo.InvariantCulture),
                        .VaporMolarFraction = V.ToString("F4", CultureInfo.InvariantCulture),
                        .Liquid1MolarFlows = Vx1.MultiplyConstY(L1).ToString("F4"),
                        .VaporMolarFlows = Vy.MultiplyConstY(V).ToString("F4"),
                        .KValuesVL1 = Ki.ToString("F4"),
                        .MixtureMolarFlows = Vz.ToString("F4"),
                        .RequestType = Interfaces.ConvergenceHelperRequestType.PSFlash})
            End If

            Return New Object() {L1, V, Vx1, Vy, T, ecount, Ki, L2, Vx2, Sx, Vs}

        End Function

        Public Overrides Function Flash_TV(ByVal Vz As Double(), ByVal T As Double, ByVal V As Double, ByVal Pref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim result As Object()

            Dim estimate As Interfaces.IConvergenceHelperResponse = Nothing

            If Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates Or
                    Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions Then

                estimate = DWSIM.SharedClasses.AI.ConvergenceAssistant.SolutionProvider?.GetSolutionEstimate(
                   New DWSIM.AI.ConvergenceAssistant.Classes.ConvergenceHelperRequest With {
                   .CompoundNames = PP.RET_VNAMES(),
                   .NumberOfCompounds = Vz.Count,
                   .MixtureMolarFlows = Vz,
                   .ModelName = PP.ComponentName,
                   .Pressure = Pref,
                   .VaporMolarFraction = V,
                   .Temperature = T,
                   .RequestType = Interfaces.ConvergenceHelperRequestType.TVFlash
               })

            End If

            Dim calcex As Exception

            Try

                If estimate IsNot Nothing And (Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates Or
                    Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions) Then

                    result = Flash_TV_1(Vz, T, V, estimate.Pressure, PP, True, estimate.KValuesVL1)

                Else

                    result = Flash_TV_1(Vz, T, V, Pref, PP, ReuseKI, PrevKi)

                End If

                Return result

            Catch ex As Exception

                calcex = ex

            End Try


            If Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_2Pass Or
                        Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions_2Pass Then

                estimate = DWSIM.SharedClasses.AI.ConvergenceAssistant.SolutionProvider?.GetSolutionEstimate(
                               New DWSIM.AI.ConvergenceAssistant.Classes.ConvergenceHelperRequest With {
                               .CompoundNames = PP.RET_VNAMES(),
                               .NumberOfCompounds = Vz.Count,
                               .MixtureMolarFlows = Vz,
                               .ModelName = PP.ComponentName,
                               .Pressure = Pref,
                               .VaporMolarFraction = V,
                               .Temperature = T,
                               .RequestType = Interfaces.ConvergenceHelperRequestType.TVFlash
                           })

                If estimate IsNot Nothing Then

                    Try

                        result = Flash_TV_1(Vz, T, V, estimate.Pressure, PP, True, estimate.KValuesVL1)

                    Catch ex As Exception

                        If Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions Or
                        Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Solutions Then

                            If estimate IsNot Nothing Then

                                Return New Object() {estimate.Liquid1MolarFlows.Sum,
                                    estimate.VaporMolarFlows.Sum,
                                    estimate.Liquid1MolarFlows.NormalizeY(),
                                    estimate.VaporMolarFlows.NormalizeY(),
                                    estimate.Pressure,
                                    0, estimate.KValuesVL1,
                                    0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector}

                            Else

                                Throw New Exception(L10n.T("{0}: Unable to calculate TV Flash with T = {1} and VF = {2}, molar fractions = {3}", PP.ComponentName, T, V, Vz.ToArrayString(PP.RET_VNAMES(), "G3")))

                            End If

                        End If

                    End Try

                Else

                    Throw calcex

                End If

            Else

                Throw calcex

            End If

            Return Nothing

        End Function

        Public Function Flash_TV_1(ByVal Vz As Double(), ByVal T As Double, ByVal V As Double, ByVal Pref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing, Optional ByVal IsRestart As Boolean = False) As Object

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Flash_TV", Name & " (TV Flash)", "Temperature/Vapor Fraction Flash Algorithm Routine", True)

            IObj?.Paragraphs.Add("This routine calculates the pressure at which the specified mixture composition finds itself in vapor-liquid equilibrium with a vapor phase mole fraction equal to V at the specified T.")

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))

            IObj?.Paragraphs.Add(String.Format("Temperature: {0} Pa", T))
            IObj?.Paragraphs.Add(String.Format("Vapor Mole Fraction: {0} ", V))
            IObj?.Paragraphs.Add(String.Format("Compounds: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz.ToMathArrayString))

            Dim Vn(1) As String, Vx(1), Vy(1), Vx_ant(1), Vy_ant(1), Vp(1), Ki(1), Ki_ant(1), fi(1) As Double
            Dim i, n, ecount As Integer
            Dim d1, d2 As Date, dt As TimeSpan
            Dim Pmin, Pmax, soma_x, soma_y As Double
            Dim L, Lf, Vf, P, Pf, deltaP As Double

            d1 = Date.Now

            etol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_External_Loop_Tolerance).ToDoubleFromInvariant
            maxit_e = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_External_Iterations)
            itol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Internal_Loop_Tolerance).ToDoubleFromInvariant
            maxit_i = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_Internal_Iterations)

            n = Vz.Length - 1

            PP = PP
            Vf = V
            L = 1 - V
            Lf = 1 - Vf
            Pf = P

            ReDim Vn(n), Vx(n), Vy(n), Vx_ant(n), Vy_ant(n), Vp(n), Ki(n), fi(n)
            Dim dFdP As Double

            Dim VTc = PP.RET_VTC()
            Dim seeded = (Pref = 0.0#)

            Vn = PP.RET_VNAMES()
            fi = Vz.Clone

            If Pref = 0.0# Then

                i = 0
                Do
                    Vp(i) = PP.AUX_PVAPi(i, T)
                    i += 1
                Loop Until i = n + 1

                ' vapour pressures of the compounds present only: one at z = 0 says nothing about this
                ' mixture (methane at z = 0 seeded the C2/C3 bubble point at 5554 Pa for 0.148 Pa)
                Dim Vpz = Enumerable.Range(0, n + 1).Where(Function(q) Vz(q) <> 0.0).Select(Function(q) Vp(q)).ToArray()
                If Vpz.Length = 0 Then Vpz = Vp

                Pmin = Vpz.Min
                Pmax = Vpz.Max

                Pref = Pmin + (1 - V) * (Pmax - Pmin)

            Else

                Pmin = Pref * 0.8
                Pmax = Pref * 1.2

            End If

            P = Pref

            'Calculate Ki`s

            If Not ReuseKI Then
                i = 0
                Do
                    Vp(i) = PP.AUX_PVAPi(i, T)
                    Ki(i) = Vp(i) / P
                    If Double.IsNaN(Ki(i)) Or Double.IsInfinity(Ki(i)) Then Ki(i) = 1.0E+20
                    i += 1
                Loop Until i = n + 1
            Else
                If Not PP.AUX_CheckTrivial(PrevKi, 0.01, Vz) Then
                    For i = 0 To n
                        Vp(i) = PP.AUX_PVAPi(i, T)
                        Ki(i) = PrevKi(i)
                        If Double.IsNaN(Ki(i)) Or Double.IsInfinity(Ki(i)) Then Ki(i) = 1.0E+20
                    Next
                Else
                    i = 0
                    Do
                        IObj?.SetCurrent
                        Vp(i) = PP.AUX_PVAPi(i, T)
                        Ki(i) = Vp(i) / P
                        If Double.IsNaN(Ki(i)) Or Double.IsInfinity(Ki(i)) Then Ki(i) = 1.0E+20
                        i += 1
                    Loop Until i = n + 1
                End If
            End If

            IObj?.Paragraphs.Add(String.Format("Initial estimates for P: {0} K", P))
            IObj?.Paragraphs.Add(String.Format("Initial estimates for K: {0}", Ki.ToMathArrayString))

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

            IObj?.Paragraphs.Add(String.Format("Initial estimates for x: {0}", Vx.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Initial estimates for y: {0}", Vy.ToMathArrayString))

            If PP.AUX_IS_SINGLECOMP(Vz) Then
                WriteDebugInfo("TV Flash [NL]: Converged in 1 iteration.")
                P = 0
                For i = 0 To n
                    IObj?.SetCurrent
                    P += Vz(i) * PP.AUX_PVAPi(i, T)
                Next
                IObj?.Close()
                ' pressure and K values from the model: see SingleCompoundSaturationP
                If Vz.Length > 1 Then P = NestedLoops.SingleCompoundSaturationP(PP, Vz, T, V, P, Ki, Vx, Vy)
                Return New Object() {L, V, Vx, Vy, P, 0, Ki, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector}
            End If

            Dim marcador3, marcador2, marcador As Integer
            Dim stmp4_ant, stmp4, Pant, fval As Double
            Dim chk As Boolean = False

            If V = 1.0# Or V = 0.0# Then

                If V = 1.0 Then
                    IObj?.Paragraphs.Add("This is a dew point calculation (V = 1).")
                Else
                    IObj?.Paragraphs.Add("This is a bubble point calculation (V = 0).")
                End If

                ' the inner-loop test reads one compound: the first one present. One at z = 0 has x = y = 0 on every
                ' pass, so testing it ended the inner loop on its second pass, unconverged.
                Dim i0 = Math.Max(0, Array.FindIndex(Vz, Function(zi) zi <> 0.0))
                Dim P0 = P

                ecount = 0
                Do

                    IObj?.SetCurrent

                    Dim IObj2 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                    Inspector.Host.CheckAndAdd(IObj2, "", "Flash_TV", "TV Flash Newton Iteration", "Temperature-Vapor Fraction Flash Algorithm Convergence Iteration Step")

                    IObj2?.Paragraphs.Add(String.Format("This is the Newton convergence loop iteration #{0}. DWSIM will use the current values of P, y and x to calculate fugacity coefficients and update K using the Property Package rigorous models.", ecount))

                    IObj2?.SetCurrent()

                    IObj2?.Paragraphs.Add(String.Format("Tentative pressure value: {0} K", P))

                    marcador3 = 0

                    Dim cont_int = 0
                    Do

                        IObj2?.SetCurrent

                        Dim IObj3 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                        Inspector.Host.CheckAndAdd(IObj3, "", "Flash_TV", "TV Flash Inner Iteration", "Temperature-Vapor Fraction Flash Algorithm Convergence Inner Iteration Step")

                        IObj3?.Paragraphs.Add(String.Format("This is the inner convergence loop iteration #{0}. DWSIM will use the current value of P to converge x and y.", ecount))

                        IObj3?.SetCurrent()

                        IObj3?.Paragraphs.Add(String.Format("Tentative value for K: {0}", Ki.ToMathArrayString))

                        Ki = PP.DW_CalcKvalue(Vx, Vy, T, P)

                        marcador = 0
                        If stmp4_ant <> 0 Then
                            marcador = 1
                        End If
                        stmp4_ant = stmp4

                        If V = 0 Then
                            i = 0
                            stmp4 = 0
                            Do
                                stmp4 = stmp4 + Ki(i) * Vx(i)
                                i = i + 1
                            Loop Until i = n + 1
                        Else
                            i = 0
                            stmp4 = 0
                            Do
                                stmp4 = stmp4 + Vy(i) / Ki(i)
                                i = i + 1
                            Loop Until i = n + 1
                        End If

                        If V = 0 Then
                            i = 0
                            Do
                                Vy_ant(i) = Vy(i)
                                Vy(i) = Ki(i) * Vx(i) / stmp4
                                i = i + 1
                            Loop Until i = n + 1
                        Else
                            i = 0
                            Do
                                Vx_ant(i) = Vx(i)
                                Vx(i) = (Vy(i) / Ki(i)) / stmp4
                                i = i + 1
                            Loop Until i = n + 1
                        End If

                        marcador2 = 0
                        If marcador = 1 Then
                            If V = 0 Then
                                If Math.Abs(Vy(i0) - Vy_ant(i0)) < itol Then
                                    marcador2 = 1
                                End If
                            Else
                                If Math.Abs(Vx(i0) - Vx_ant(i0)) < itol Then
                                    marcador2 = 1
                                End If
                            End If
                        End If

                        cont_int = cont_int + 1

                        IObj3?.Paragraphs.Add(String.Format("Updated x: {0}", Vx.ToMathArrayString))
                        IObj3?.Paragraphs.Add(String.Format("Updated y: {0}", Vy.ToMathArrayString))

                        IObj3?.Close()

                    Loop Until marcador2 = 1 Or Double.IsNaN(stmp4) Or cont_int > maxit_i

                    IObj2?.Paragraphs.Add(String.Format("Updated x: {0}", Vx.ToMathArrayString))
                    IObj2?.Paragraphs.Add(String.Format("Updated y: {0}", Vy.ToMathArrayString))

                    Dim K1(n), K2(n), dKdP(n) As Double

                    IObj?.SetCurrent
                    K1 = PP.DW_CalcKvalue(Vx, Vy, T, P)
                    IObj?.SetCurrent
                    K2 = PP.DW_CalcKvalue(Vx, Vy, T, P * 1.001)

                    For i = 0 To n
                        dKdP(i) = (K2(i) - K1(i)) / (0.001 * P)
                    Next

                    IObj2?.Paragraphs.Add(String.Format("K: {0}", Ki.ToMathArrayString))

                    IObj2?.Paragraphs.Add(String.Format("dK/dP: {0}", dKdP.ToMathArrayString))

                    fval = stmp4 - 1

                    ecount += 1

                    i = 0
                    dFdP = 0
                    Do
                        If V = 0 Then
                            dFdP = dFdP + Vx(i) * dKdP(i)
                        Else
                            dFdP = dFdP - Vy(i) / (Ki(i) ^ 2) * dKdP(i)
                        End If
                        i = i + 1
                    Loop Until i = n + 1

                    If (P - fval / dFdP) < 0 Then

                        P = (P + Pant) / 2

                    Else

                        Pant = P

                        deltaP = -fval / dFdP

                        ' a stalled step ends the loop only when it is small against P (the absolute 1E-7 Pa is no
                        ' step at all below 1 Pa) and the objective is nearly met
                        If Abs(deltaP) < etol / 1000 * Math.Min(1.0, P) And Abs(fval) < 10 * etol And ecount > 5 Then Exit Do

                        If Abs(deltaP) > 0.1 * P And ecount < 5 Then
                            P = P + Sign(deltaP) * 0.1 * P
                        Else
                            P = P + deltaP
                        End If

                    End If

                    IObj2?.Paragraphs.Add(String.Format("Pressure error: {0} K", deltaP))

                    IObj2?.Paragraphs.Add(String.Format("Updated Pressure: {0} K", P))

                    WriteDebugInfo("TV Flash [NL]: Iteration #" & ecount & ", P = " & P & ", VF = " & V)

                    If Not PP.CurrentMaterialStream.Flowsheet Is Nothing Then PP.CurrentMaterialStream.Flowsheet.CheckStatus()

                    IObj2?.Close()

                Loop Until Math.Abs(fval) < etol Or Double.IsNaN(P) = True Or ecount > maxit_e

                ' Near the critical point sum(K x) - 1 is flat in P (|dF/d ln P| = |dFdP P| << 1): the stop test
                ' |fval| < etol and the last Newton step on the fixed-composition derivative leave P up to a few
                ' percent off the saturation line. Refine with a full Newton in (ln K, ln P); keep the loop's
                ' result when the refinement fails.
                ' A bubble point from the seed (Pref = 0) is also refined when its last inner loop did not converge.
                ' The seed, the largest vapour pressure, is far above the bubble line when a compound is supercritical:
                ' there the inner loop slides towards K = 1, sum(K x) - 1 goes to zero at any P, and the stop test
                ' accepted pressures up to 1400 times the bubble pressure. A restart (IsRestart) accepts confirmed
                ' results only.
                Dim checked = V = 0.0 AndAlso (seeded OrElse IsRestart)
                Dim slide = checked AndAlso marcador2 <> 1
                Dim unconfirmed = False
                If Not Double.IsNaN(P) AndAlso ecount <= maxit_e AndAlso (Math.Abs(dFdP * P) < 0.1 OrElse slide) AndAlso Not PP.AUX_CheckTrivial(Ki, 0.01, Vz) Then
                    Dim refined = RefineSaturationPoint(Vz, T, V, P, Ki, PP)
                    If refined IsNot Nothing Then
                        P = DirectCast(refined(0), Double)
                        Ki = DirectCast(refined(1), Double())
                        Vx = DirectCast(refined(2), Double())
                        Vy = DirectCast(refined(3), Double())
                        IObj?.Paragraphs.Add(String.Format("Near-critical refinement (full Newton in ln K, ln P): P = {0} Pa", P))
                    Else
                        unconfirmed = slide OrElse (checked AndAlso IsRestart)
                    End If
                End If

                ' Unconfirmed, out of iterations or NaN: restart from pressures 15 % apart below the result (or below
                ' the seed), down to 1/25 of it, and return the first confirmed result.
                If checked AndAlso Not IsRestart AndAlso (unconfirmed OrElse ecount > maxit_e OrElse Double.IsNaN(P)) Then
                    Dim Ptry = If(unconfirmed, Math.Min(P, P0), P0)
                    For k = 1 To 20
                        Ptry *= 0.85
                        Try
                            Dim restarted = Flash_TV_1(Vz, T, V, Ptry, PP, False, Nothing, True)
                            IObj?.Paragraphs.Add(String.Format("Restarted from P = {0} Pa.", Ptry))
                            IObj?.Close()
                            Return restarted
                        Catch ex As Exception
                        End Try
                    Next
                End If
                If unconfirmed OrElse (IsRestart AndAlso Double.IsNaN(P)) Then Throw New Exception(L10n.T("TV Flash [NL]: didn't find a bubble point (the result at P = {0} Pa is not a saturation point).", P))

            Else

                ecount = 0

                IObj?.SetCurrent

                Dim IObj2 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                Inspector.Host.CheckAndAdd(IObj2, "", "Flash_TV", "TV Flash Newton Iteration", "Temperature-Vapor Fraction Flash Algorithm Convergence Iteration Step")

                IObj2?.Paragraphs.Add(String.Format("This is the Newton convergence loop iteration #{0}. DWSIM will use the current values of P, y and x to calculate fugacity coefficients and update K using the Property Package rigorous models.", ecount))

                IObj2?.SetCurrent()

                IObj2?.Paragraphs.Add(String.Format("Tentative temperature value: {0} K", T))

                Do

                    IObj2?.SetCurrent

                    Dim IObj3 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                    Inspector.Host.CheckAndAdd(IObj3, "", "Flash_TV", "TV Flash Inner Iteration", "Temperature-Vapor Fraction Flash Algorithm Convergence Inner Iteration Step")

                    IObj3?.Paragraphs.Add(String.Format("This is the inner convergence loop iteration #{0}. DWSIM will use the current value of P to converge x and y.", ecount))

                    IObj3?.SetCurrent()

                    IObj3?.Paragraphs.Add(String.Format("Tentative value for K: {0}", Ki.ToMathArrayString))

                    Ki = PP.DW_CalcKvalue(Vx, Vy, T, P)

                    i = 0
                    Do
                        If Vz(i) <> 0 Then
                            Vy_ant(i) = Vy(i)
                            Vx_ant(i) = Vx(i)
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

                    IObj2?.Paragraphs.Add(String.Format("Updated x: {0}", Vx.ToMathArrayString))
                    IObj2?.Paragraphs.Add(String.Format("Updated y: {0}", Vy.ToMathArrayString))

                    If V <= 0.5 Then

                        i = 0
                        stmp4 = 0
                        Do
                            stmp4 = stmp4 + Ki(i) * Vx(i)
                            i = i + 1
                        Loop Until i = n + 1

                        Dim K1(n), K2(n), dKdP(n) As Double

                        IObj2?.SetCurrent

                        K1 = PP.DW_CalcKvalue(Vx, Vy, T, P)

                        IObj2?.SetCurrent

                        K2 = PP.DW_CalcKvalue(Vx, Vy, T, P * 1.001)

                        For i = 0 To n
                            dKdP(i) = (K2(i) - K1(i)) / (0.001 * P)
                        Next

                        i = 0
                        dFdP = 0
                        Do
                            dFdP = dFdP + Vx(i) * dKdP(i)
                            i = i + 1
                        Loop Until i = n + 1

                        IObj2?.Paragraphs.Add(String.Format("dK/dP: {0}", dKdP.ToMathArrayString))

                    Else

                        i = 0
                        stmp4 = 0
                        Do
                            stmp4 = stmp4 + Vy(i) / Ki(i)
                            i = i + 1
                        Loop Until i = n + 1

                        Dim K1(n), K2(n), dKdP(n) As Double

                        IObj2?.SetCurrent
                        K1 = PP.DW_CalcKvalue(Vx, Vy, T, P)
                        IObj2?.SetCurrent
                        K2 = PP.DW_CalcKvalue(Vx, Vy, T, P * 1.001)

                        For i = 0 To n
                            dKdP(i) = (K2(i) - K1(i)) / (0.001 * P)
                        Next

                        i = 0
                        dFdP = 0
                        Do
                            dFdP = dFdP - Vy(i) / (Ki(i) ^ 2) * dKdP(i)
                            i = i + 1
                        Loop Until i = n + 1

                        IObj2?.Paragraphs.Add(String.Format("dK/dP: {0}", dKdP.ToMathArrayString))

                    End If

                    ecount += 1

                    fval = stmp4 - 1

                    If (P - fval / dFdP) < 0 Then

                        P = (P + Pant) / 2

                    Else

                        Pant = P

                        deltaP = -fval / dFdP

                        ' a stalled step ends the loop only when it is small against P (the absolute 1E-7 Pa is no
                        ' step at all below 1 Pa) and the objective is nearly met
                        If Abs(deltaP) < etol / 1000 * Math.Min(1.0, P) And Abs(fval) < 10 * etol And ecount > 5 Then Exit Do

                        If Abs(deltaP) > 0.1 * P And ecount < 5 Then
                            P = P + Sign(deltaP) * 0.1 * P
                        Else
                            P = P + deltaP
                        End If

                    End If

                    IObj2?.Paragraphs.Add(String.Format("Pressure error: {0} K", deltaP))

                    IObj2?.Paragraphs.Add(String.Format("Updated Pressure: {0} K", P))

                    WriteDebugInfo("TV Flash [NL]: Iteration #" & ecount & ", P = " & P & ", VF = " & V)

                    If Not PP.CurrentMaterialStream.Flowsheet Is Nothing Then PP.CurrentMaterialStream.Flowsheet.CheckStatus()

                    IObj2?.Close()

                Loop Until Math.Abs(fval) < etol Or Double.IsNaN(P) = True Or ecount > maxit_e

            End If

            d2 = Date.Now

            dt = d2 - d1

            If ecount > maxit_e Then
                Dim ex As New Exception(Calculator.GetLocalString("PropPack_FlashMaxIt2") & String.Format(" (T = {0} K, P = {1} Pa, MoleFracs = {2})", T.ToString("N2"), P.ToString("N2"), Vz.ToArrayString()))
                ex.Data.Add("DetailedDescription", L10n.T("The Flash Algorithm was unable to converge to a solution."))
                ex.Data.Add("UserAction", L10n.T("Try another Property Package and/or Flash Algorithm."))
                Throw ex
            End If

            If PP.AUX_CheckTrivial(Ki, 0.01, Vz) Then Throw New Exception(L10n.T("TV Flash [NL]: Invalid result: converged to the trivial solution (P = {0} ).", P))
            If SaturationPointRejected(Vz, T, P, V, Vx, Vy, PP) Then Throw New Exception(L10n.T("TV Flash [NL]: Invalid result: the feed doesn't have an incipient phase at P = {0} Pa (not a saturation point).", P))

            WriteDebugInfo("TV Flash [NL]: Converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")

            IObj?.Paragraphs.Add("The algorithm converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")

            IObj?.Paragraphs.Add(String.Format("Final converged value for P: {0}", P))

            IObj?.Close()

            If SharedClasses.AI.ConvergenceAssistant.Manager IsNot Nothing Then
                DWSIM.SharedClasses.AI.ConvergenceAssistant.Manager?.StoreData(
                New AI.ConvergenceAssistant.Classes.ConvergenceHelperTrainingData With {
                    .CompoundNames = PP.RET_VNAMES(),
                    .ModelName = PP.ComponentName,
                    .NumberOfCompounds = Ki.Count,
                    .Temperature = T.ToString("F4", CultureInfo.InvariantCulture),
                    .Pressure = P.ToString("F4", CultureInfo.InvariantCulture),
                    .VaporMolarFraction = V.ToString("F4", CultureInfo.InvariantCulture),
                    .Liquid1MolarFlows = Vx.MultiplyConstY(L).ToString("F4"),
                    .VaporMolarFlows = Vy.MultiplyConstY(V).ToString("F4"), .KValuesVL1 = Ki.ToString("F4"), .MixtureMolarFlows = Vz.ToString("F4"),
                    .RequestType = Interfaces.ConvergenceHelperRequestType.TVFlash})
            End If

            Return New Object() {L, V, Vx, Vy, P, ecount, Ki, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector}

        End Function

        ''' <summary>
        ''' Newton refinement of a bubble (V = 0) or dew (V = 1) point at fixed T. Unknowns: ln K of the compounds
        ''' present and ln P. Equations: ln K_i = ln K_i(x, y, T, P) from the same DW_CalcKvalue the loop uses
        ''' (bubble: x = z, y = z K / sum; dew: y = z, x = (z / K) / sum) and sum - 1 = 0. Returns {P, K, x, y}, or
        ''' Nothing when the Newton does not converge in 30 iterations, ends at the trivial solution, moves P by more
        ''' than 10 % or reverses the K-values (next to the critical point the bubble and dew equations share roots).
        ''' </summary>
        Private Function RefineSaturationPoint(Vz As Double(), T As Double, V As Double, P As Double, Ki As Double(),
                                               PP As PropertyPackages.PropertyPackage) As Object()

            Dim idx = Enumerable.Range(0, Vz.Length).Where(Function(i) Vz(i) > 0.0).ToArray()
            Dim nc = idx.Length, nx = nc + 1
            If nc < 2 OrElse Not P > 0.0 OrElse Double.IsInfinity(P) Then Return Nothing
            If idx.Any(Function(i) Not Ki(i) > 0.0 OrElse Double.IsInfinity(Ki(i))) Then Return Nothing

            Dim zs = idx.Sum(Function(i) Vz(i))
            Dim zn(Vz.Length - 1) As Double
            For Each ic In idx
                zn(ic) = Vz(ic) / zs
            Next

            Dim u(nx - 1), u0(nc - 1) As Double
            For k = 0 To nc - 1
                u(k) = Math.Log(Ki(idx(k)))
                u0(k) = u(k)
            Next
            u(nc) = Math.Log(P)

            ' the incipient phase, normalized: vapour y = z K on the bubble side, liquid x = z / K on the dew side;
            ' s(0) returns the unnormalized sum
            Dim incipient = Function(w As Double(), s As Double()) As Double()
                                Dim inc(Vz.Length - 1) As Double
                                s(0) = 0.0
                                For k = 0 To nc - 1
                                    inc(idx(k)) = zn(idx(k)) * Math.Exp(If(V = 0.0, w(k), -w(k)))
                                    s(0) += inc(idx(k))
                                Next
                                For k = 0 To nc - 1
                                    inc(idx(k)) /= s(0)
                                Next
                                Return inc
                            End Function

            Dim resid = Function(w As Double()) As Double()
                            Dim s(0) As Double
                            Dim inc = incipient(w, s)
                            Dim Kc = If(V = 0.0, PP.DW_CalcKvalue(zn, inc, T, Math.Exp(w(nc))), PP.DW_CalcKvalue(inc, zn, T, Math.Exp(w(nc))))
                            Dim f(nx - 1) As Double
                            For k = 0 To nc - 1
                                f(k) = w(k) - Math.Log(Kc(idx(k)))
                            Next
                            f(nc) = s(0) - 1.0
                            Return f
                        End Function

            Dim converged = False
            For it = 1 To 30
                Dim f = resid(u)
                If f.Any(Function(q) Double.IsNaN(q) OrElse Double.IsInfinity(q)) Then Return Nothing
                Dim J As New Mapack.Matrix(nx, nx), b As New Mapack.Matrix(nx, 1)
                For c = 0 To nx - 1
                    Dim uc = DirectCast(u.Clone(), Double())
                    uc(c) += 0.000001
                    Dim fc = resid(uc)
                    For r = 0 To nx - 1
                        J(r, c) = (fc(r) - f(r)) / 0.000001
                    Next
                Next
                For r = 0 To nx - 1
                    b(r, 0) = -f(r)
                Next
                Dim d(nx - 1) As Double
                Try
                    Dim lu As New Mapack.LuDecomposition(J)
                    Dim sol = lu.Solve(b)
                    For r = 0 To nx - 1
                        d(r) = sol(r, 0)
                    Next
                Catch ex As Exception
                    Return Nothing
                End Try
                If d.Any(Function(q) Double.IsNaN(q) OrElse Double.IsInfinity(q)) Then Return Nothing
                ' damped to 0.5 in ln K and 5 % in P per iteration
                Dim sc = Math.Max(1.0, Math.Max(d.Take(nc).Max(Function(q) Math.Abs(q)) / 0.5, Math.Abs(d(nc)) / 0.05))
                For r = 0 To nx - 1
                    u(r) += d(r) / sc
                Next
                ' converged on the step, relative to ln K: a slide towards the trivial solution never meets it
                If sc = 1.0 AndAlso Math.Abs(d(nc)) < 0.0000001 AndAlso
                    d.Take(nc).Max(Function(q) Math.Abs(q)) < 0.000001 * u.Take(nc).Max(Function(q) Math.Abs(q)) Then
                    converged = True
                    Exit For
                End If
            Next
            If Not converged Then Return Nothing

            Dim dot As Double = 0.0
            For k = 0 To nc - 1
                dot += u(k) * u0(k)
            Next
            If Not u.Take(nc).Max(Function(q) Math.Abs(q)) > 0.001 OrElse Not Math.Abs(u(nc) - Math.Log(P)) < 0.1 OrElse Not dot > 0.0 Then Return Nothing

            Dim Kn = DirectCast(Ki.Clone(), Double())
            For k = 0 To nc - 1
                Kn(idx(k)) = Math.Exp(u(k))
            Next
            Dim incn = incipient(u, New Double(0) {})
            If V = 0.0 Then
                Return New Object() {Math.Exp(u(nc)), Kn, zn, incn}
            Else
                Return New Object() {Math.Exp(u(nc)), Kn, incn, zn}
            End If

        End Function

        ''' <summary>
        ''' 
        ''' </summary>
        ''' <param name="Vz">Vector of molar fractions</param>
        ''' <param name="P">Pressure in Pa</param>
        ''' <param name="V">Vapor Molar Fraction (V = 0 - bubble point, V = 1 - dew point)</param>
        ''' <param name="Tref">Initial estimate for temperature</param>
        ''' <param name="PP">Property Package object</param>
        ''' <param name="ReuseKI">true to use previous K-values</param>
        ''' <param name="PrevKi">Previous K-values</param>
        ''' <returns></returns>
        Public Overrides Function Flash_PV(ByVal Vz As Double(), ByVal P As Double, ByVal V As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim result As Object()
            Dim Kvals As Double()
            Dim trivial As Boolean = False
            Dim fromzero As Object() = Nothing

            Dim estimate As Interfaces.IConvergenceHelperResponse = Nothing

            If Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates Or
                    Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions Then

                estimate = DWSIM.SharedClasses.AI.ConvergenceAssistant.SolutionProvider?.GetSolutionEstimate(
                   New DWSIM.AI.ConvergenceAssistant.Classes.ConvergenceHelperRequest With {
                   .CompoundNames = PP.RET_VNAMES(),
                   .NumberOfCompounds = Vz.Count,
                   .MixtureMolarFlows = Vz,
                   .ModelName = PP.ComponentName,
                   .Pressure = P,
                   .VaporMolarFraction = V,
                   .Temperature = Tref,
                   .RequestType = Interfaces.ConvergenceHelperRequestType.PVFlash
               })

            End If

            If estimate IsNot Nothing And (Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates Or
                    Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions) Then

                result = Flash_PV_1(Vz, P, V, estimate.Temperature, PP, True, estimate.KValuesVL1)
                If result.Count = 1 Then result = Flash_PV_1(Vz, P, V, estimate.Temperature, PP, True, estimate.KValuesVL1, True)

            Else

                result = Flash_PV_1(Vz, P, V, Tref, PP, ReuseKI, PrevKi)
                If result.Count = 1 Then result = Flash_PV_1(Vz, P, V, Tref, PP, ReuseKI, PrevKi, True)

            End If

            'check if solution is valid.

            Dim deltaT As Double = 100

            If result.Count > 1 Then

                deltaT = result(11)

            End If

            'Every dew point is checked against the stability of the vapour once the fallbacks below have
            'run: with more than one liquid branch the first attempt can converge on the wrong one.
            Dim checkdew As Boolean = Not AcceptStalledSaturationPoint AndAlso V = 1.0
            Dim Tfirst As Double = If(result.Count > 1, Convert.ToDouble(result(4)), Tref)

            'A bubble point whose equation holds at the returned point has converged, whatever step the loop
            'took last: Flash_PV_1 exits on its residual. It is neither retried from the ideal-solution seed nor
            'sent to the pressure stepping below, both of which can end on another root of the equation, far
            'from the caller's estimate. Only a point the check against the model at the end would keep
            '(SaturationPointHolds, which also rejects the trivial solution, where the equation holds at any
            'temperature) skips them; any other result takes the fallbacks as before.
            If Not AcceptStalledSaturationPoint AndAlso Not CalculatingAzeotrope AndAlso V = 0 AndAlso Math.Abs(deltaT) > 0.01 AndAlso
                BubblePointEquationHolds(result, PP) AndAlso SaturationPointHolds(Vz, P, V, result, PP) Then
                deltaT = 0.0
            End If

            'A bubble or dew point that did not converge from the caller's seed is tried once more
            'from the ideal-solution seed, with K values from the package, before the pressure
            'stepping below, which costs a dozen flashes.
            If Not AcceptStalledSaturationPoint And Math.Abs(deltaT) > 0.01 And (V = 0 Or V = 1) And (Tref <> 0.0 Or ReuseKI) Then
                Dim retry As Object() = Flash_PV_1(Vz, P, V, 0.0, PP, False, Nothing)
                If retry.Count = 1 Then retry = Flash_PV_1(Vz, P, V, 0.0, PP, False, Nothing, True)
                If retry.Count > 1 AndAlso Math.Abs(retry(11)) <= 0.01 Then
                    result = retry
                    deltaT = retry(11)
                End If
            End If

            If Math.Abs(deltaT) > 0.01 And (V = 0 Or V = 1) Then

                'solution is not valid. 

                If estimate Is Nothing And Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_2Pass Or
                        Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions_2Pass Then

                    estimate = DWSIM.SharedClasses.AI.ConvergenceAssistant.SolutionProvider?.GetSolutionEstimate(
                       New DWSIM.AI.ConvergenceAssistant.Classes.ConvergenceHelperRequest With {
                       .CompoundNames = PP.RET_VNAMES(),
                       .NumberOfCompounds = Vz.Count,
                       .MixtureMolarFlows = Vz,
                       .ModelName = PP.ComponentName,
                       .Pressure = P,
                       .VaporMolarFraction = V,
                       .Temperature = Tref,
                       .RequestType = Interfaces.ConvergenceHelperRequestType.PVFlash
                   })

                End If

                If estimate IsNot Nothing And (Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_2Pass Or
                    Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions_2Pass) Then

                    result = Flash_PV_1(Vz, P, V, estimate.Temperature, PP, True, estimate.KValuesVL1)
                    If result.Count = 1 Then result = Flash_PV_1(Vz, P, V, estimate.Temperature, PP, True, estimate.KValuesVL1, True)

                Else

                    Dim Tlist, Plist As New List(Of Double)
                    Dim Pl As Double = 101325
                    Dim deltaPl = (P / 2 - 101325) / 10
                    Dim Tl As Double = 0.0
                    For i = 0 To 10
                        result = Flash_PV_1(Vz, Pl, V, Tl, PP, ReuseKI, PrevKi)
                        If result.Count = 1 Then result = Flash_PV_1(Vz, Pl, V, Tl, PP, ReuseKI, PrevKi, True)
                        If result.Count = 1 Then Exit For
                        Tl = result(4)
                        Kvals = result(6)
                        Tlist.Add(Tl)
                        Plist.Add(Pl)
                        Pl += 101325
                    Next
                    If result.Count > 1 Then
                        'extrapolate Tl
                        Tl = Interpolate.RationalWithPoles(Plist, Tlist).Interpolate(P)
                        If Tl > 0.0 OrElse AcceptStalledSaturationPoint OrElse CheckedByCaller Then
                            result = Flash_PV_1(Vz, P, V, Tl, PP, True, Kvals)
                            If result.Count = 1 Then result = Flash_PV_1(Vz, P, V, Tl, PP, True, Kvals, True)
                        Else
                            'extrapolated from another branch to a temperature below zero, where the
                            'equation of state throws (NestedLoops3PV3, which takes the ideal-solution answer
                            'unchecked, keeps the exception)
                            result = New Object() {-1}
                        End If
                        If result.Count > 1 Then
                            deltaT = result(11)
                        Else
                            deltaT = 100
                        End If
                        If Math.Abs(deltaT) > 0.01 Then
                            'try previous calculation mode
                            result = Flash_PV_1(Vz, P, V, Tref, PP, ReuseKI, PrevKi)
                            If result.Count = 1 Then result = Flash_PV_1(Vz, P, V, Tref, PP, ReuseKI, PrevKi, True)
                        End If
                    End If

                End If

            End If

            'check if converged to the trivial solution.

            'An activity-coefficient package has no trivial solution: its K (gamma Psat / P) comes from
            'two separate models and is near 1 only close to a real azeotrope, where Flash_PV_1 has already
            'rejected K within 0.01 of 1. The loose 0.21 test flagged every near-azeotropic bubble or dew
            'point as trivial and solved it 13 more times (from T = 0, then at 11 pressures from 1 atm up
            'and an extrapolation), which returned the same temperature.
            If result.Count > 1 AndAlso PP.PackageType <> PropertyPackages.PackageType.ActivityCoefficient Then
                Kvals = result(6)
                If PP.AUX_CheckTrivial(Kvals, 0.21, Vz) Then trivial = True
            End If

            If result.Count = 1 Or trivial Then
                result = Flash_PV_1(Vz, P, V, 0.0, PP, False, Nothing)
                If result.Count = 1 Then result = Flash_PV_1(Vz, P, V, 0.0, PP, False, Nothing, True)
                If result.Count > 1 Then
                    Kvals = result(6)
                    If PP.AUX_CheckTrivial(Kvals, 0.2, Vz) Then trivial = True
                    'A bubble point of the model found by this retry, away from the trivial solution, is kept: the
                    'flag still sends the flash to the pressure stepping below, and where that finds nothing it stands.
                    If trivial AndAlso Not AcceptStalledSaturationPoint AndAlso Not CalculatingAzeotrope AndAlso V = 0.0 AndAlso
                        SaturationPointHolds(Vz, P, V, result, PP) Then fromzero = result
                End If
            End If

            If result.Count = 1 And P > 101325 Or trivial Then
                'Try quadratic extrapolation For initial T
                Dim Tlist, Plist As New List(Of Double)
                Dim Pl As Double = 101325
                Dim deltaPl = (P / 2 - 101325) / 10
                Dim Tl As Double = 0.0
                For i = 0 To 10
                    result = Flash_PV_1(Vz, Pl, V, Tl, PP, ReuseKI, PrevKi)
                    If result.Count = 1 Then result = Flash_PV_1(Vz, Pl, V, Tl, PP, ReuseKI, PrevKi, True)
                    If result.Count = 1 Then Exit For
                    Tl = result(4)
                    Kvals = result(6)
                    Tlist.Add(Tl)
                    Plist.Add(Pl)
                    Pl += 101325
                Next
                If result.Count > 1 Then
                    'extrapolate Tl
                    Tl = Interpolate.RationalWithPoles(Plist, Tlist).Interpolate(P)
                    If Tl > 0.0 OrElse AcceptStalledSaturationPoint OrElse CheckedByCaller Then
                        result = Flash_PV_1(Vz, P, V, Tl, PP, True, Kvals)
                        If result.Count = 1 Then result = Flash_PV_1(Vz, P, V, Tl, PP, True, Kvals, True)
                    Else
                        result = New Object() {-1}
                    End If
                End If
                If result.Count = 1 AndAlso fromzero IsNot Nothing Then result = fromzero
            End If

            If checkdew Then result = DewPointOnStableBranch(Vz, P, Tfirst, result, PP)

            'The fallbacks above hand back their last attempt whether it converged or not. A bubble or
            'dew point is returned only when the temperature loop converged on it.
            'That step is the one the loop took last: a bubble-point loop that stops on its residual right after a
            'large step has converged, and is kept when the model confirms the point.
            If Not AcceptStalledSaturationPoint AndAlso result.Count > 1 AndAlso (V = 0 Or V = 1) AndAlso Math.Abs(result(11)) > 0.01 Then
                If V = 0.0 AndAlso Not CalculatingAzeotrope AndAlso SaturationPointHolds(Vz, P, V, result, PP) Then
                    result(11) = 0.0
                Else
                    result = New Object() {-1}
                End If
            End If
            'Nor is one whose incipient phase is none: Wilson's K values, which the package substitutes next to
            'the trivial solution, can hold the loop on a point where the model has a single phase. That result
            'fails outright, since the ideal-solution fallback below would put Raoult's law in its place. The
            'bubble and dew points of the azeotrope interpolation keep the earlier acceptance.
            If Not AcceptStalledSaturationPoint AndAlso Not CalculatingAzeotrope AndAlso result.Count > 1 AndAlso SaturationPointRejected(Vz, result(4), P, V, result(2), result(3), PP) Then
                Throw New Exception(L10n.T("PV Flash [NL]: Invalid result: the feed doesn't have an incipient phase at T = {0} K (not a saturation point).", result(4)))
            End If

            'Nor is a result between the bubble and dew points that is no two-phase state of the model.
            If Not AcceptStalledSaturationPoint AndAlso Not CalculatingAzeotrope AndAlso Not CheckedByCaller AndAlso result.Count > 1 AndAlso V > 0.0 AndAlso V < 1.0 AndAlso
                Not TwoPhaseResultHolds(Vz, P, result, PP) Then result = New Object() {-1}

            Dim idealcalc As Boolean = Me.FlashSettings(Interfaces.Enums.FlashSetting.PVFlash_TryIdealCalcOnFailure)
            If result.Count = 1 And idealcalc Then
                Using IPP As New RaoultPropertyPackage()
                    IPP.CurrentMaterialStream = PP.CurrentMaterialStream
                    result = Flash_PV_1(Vz, P, V, 0.0, IPP, ReuseKI, PrevKi)
                    If result.Count = 1 Then result = Flash_PV_1(Vz, P, V, 0.0, IPP, ReuseKI, PrevKi, True)
                    If result.Count = 1 And V = 0.0 Then
                        result = Flash_PV_4(Vz, P, V, 0.0, IPP, ReuseKI, PrevKi)
                    End If
                End Using
                'Raoult's law answers with a temperature of the ideal solution: it stands only where the model
                'confirms it
                If Not AcceptStalledSaturationPoint AndAlso Not CalculatingAzeotrope AndAlso result.Count > 1 AndAlso Not TypeOf PP Is RaoultPropertyPackage AndAlso
                    Not CheckedByCaller AndAlso Not IdealResultHolds(Vz, P, V, result, PP) Then
                    result = New Object() {-1}
                End If
            End If

            If result.Count = 1 Then

                If Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions Or
                        Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Solutions Or
                        Settings.AIAssistedConvergenceLevel = Settings.AIAssistedConvergenceMode.Provide_Initial_Estimates_and_Solutions_2Pass Then

                    If estimate IsNot Nothing Then

                        Return New Object() {estimate.Liquid1MolarFlows.Sum,
                            estimate.VaporMolarFlows.Sum,
                            estimate.Liquid1MolarFlows.NormalizeY(),
                            estimate.VaporMolarFlows.NormalizeY(),
                            estimate.Temperature,
                            0, estimate.KValuesVL1,
                            0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector, deltaT}

                    Else

                        Throw New Exception(L10n.T("{0}: Unable to calculate PV Flash with P = {1} and VF = {2}, molar fractions = {3}", PP.ComponentName, P, V, Vz.ToArrayString(PP.RET_VNAMES(), "G3")))

                    End If

                Else

                    Throw New Exception(L10n.T("{0}: Unable to calculate PV Flash with P = {1} and VF = {2}, molar fractions = {3}", PP.ComponentName, P, V, Vz.ToArrayString(PP.RET_VNAMES(), "G3")))

                End If

            Else

                'Return New Object() {L, V, Vx, Vy, T, ecount, Ki, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector, deltaT}

                If SharedClasses.AI.ConvergenceAssistant.Manager IsNot Nothing Then
                    DWSIM.SharedClasses.AI.ConvergenceAssistant.Manager?.StoreData(
                        New AI.ConvergenceAssistant.Classes.ConvergenceHelperTrainingData With {
                        .CompoundNames = PP.RET_VNAMES(), .ModelName = PP.ComponentName, .NumberOfCompounds = Vz.Count,
                        .Temperature = Convert.ToDouble(result(4)).ToString("F4", CultureInfo.InvariantCulture),
                        .Pressure = P.ToString("F4", CultureInfo.InvariantCulture),
                        .VaporMolarFraction = Convert.ToDouble(result(1)).ToString("F4", CultureInfo.InvariantCulture),
                        .Liquid1MolarFlows = DirectCast(result(2), Double()).MultiplyConstY(result(0)).ToString("F4"),
                        .VaporMolarFlows = DirectCast(result(3), Double()).MultiplyConstY(result(1)).ToString("F4"),
                        .KValuesVL1 = DirectCast(result(6), Double()).ToString("F4"), .MixtureMolarFlows = Vz.ToString("F4"),
                        .RequestType = Interfaces.ConvergenceHelperRequestType.PVFlash})
                End If

                Return result

            End If

        End Function

        ''' <summary>
        ''' Robust initial temperature estimate for the PV flash.
        ''' </summary>
        ''' <remarks>
        ''' Solves the ideal-K Rachford-Rice equation Sum(z_i (K_i - 1) / (1 + V (K_i - 1))) = 0
        ''' with K_i = Psat_i(T)/P for the specified vapour fraction V. That objective is monotonically
        ''' increasing in T, so a single sign-changing bracket plus bisection lands on the ideal flash
        ''' temperature directly - the bubble temperature at V = 0, the dew temperature at V = 1, and the
        ''' consistent value in between. Seeding the Newton loop this way avoids starting from the
        ''' extrapolated saturation temperature of a component that is supercritical at P (a heavy end of a
        ''' natural gas can report a Tsat of 1000+ K at 40 bar), which sent the dew-side loop diverging to
        ''' NaN. Falls back to the Tsat-weighted average when the objective cannot be bracketed.
        ''' </remarks>
        Friend Shared Function EstimatePVTemperature(ByVal Vz As Double(), ByVal P As Double, ByVal V As Double,
                                               ByVal PP As PropertyPackages.PropertyPackage, ByVal Tsat As Double()) As Double

            Dim nc As Integer = Vz.Length - 1

            Dim rr = Function(Tval As Double) As Double
                         Dim s As Double = 0.0
                         For j = 0 To nc
                             If Vz(j) > 0.0 Then
                                 Dim Kj As Double = PP.AUX_PVAPi(j, Tval) / P
                                 If Double.IsNaN(Kj) OrElse Double.IsInfinity(Kj) Then Kj = 1.0E+20
                                 If Kj < 1.0E-300 Then Kj = 1.0E-300
                                 Dim denom As Double = 1.0 + V * (Kj - 1.0)
                                 If Math.Abs(denom) < 1.0E-300 Then denom = 1.0E-300
                                 s += Vz(j) * (Kj - 1.0) / denom
                             End If
                         Next
                         Return s
                     End Function

            ' Tsat-weighted average, used as the fallback when bracketing fails.
            Dim Tweighted As Double = 0.0
            Dim wsum As Double = 0.0
            For j = 0 To nc
                If Vz(j) > 0.0 AndAlso Not Double.IsNaN(Tsat(j)) AndAlso Tsat(j) > 0.0 Then
                    Tweighted += Vz(j) * Tsat(j)
                    wsum += Vz(j)
                End If
            Next
            If wsum > 0.0 Then Tweighted /= wsum Else Tweighted = 273.15

            ' Bracket the root: the objective is negative at low T and positive at high T.
            Dim Tlo As Double = 30.0
            Dim Thi As Double = 1000.0
            For j = 0 To nc
                If Vz(j) > 0.0 AndAlso Not Double.IsNaN(Tsat(j)) AndAlso Tsat(j) * 1.2 > Thi Then Thi = Tsat(j) * 1.2
            Next

            Dim flo As Double = rr(Tlo)
            Dim fhi As Double = rr(Thi)

            If Double.IsNaN(flo) OrElse Double.IsNaN(fhi) OrElse flo * fhi > 0.0 Then
                Return Tweighted
            End If

            Dim Tmid As Double = 0.5 * (Tlo + Thi)
            For k = 1 To 200
                Tmid = 0.5 * (Tlo + Thi)
                Dim fm As Double = rr(Tmid)
                If Double.IsNaN(fm) Then Return Tweighted
                If Math.Abs(fm) < 1.0E-8 OrElse (Thi - Tlo) < 0.01 Then Exit For
                If fm * flo < 0.0 Then
                    Thi = Tmid
                Else
                    Tlo = Tmid
                    flo = fm
                End If
            Next

            Return Tmid

        End Function


        ''' <summary>
        ''' K values with the compounds that cannot enter the vapour pinned down.
        ''' </summary>
        ''' <remarks>
        ''' A salt or an ion is dissolved in the liquid, not suspended in it: it has to stay in the
        ''' equilibrium basis, because it dilutes the volatile compounds and that dilution is what
        ''' shifts the boiling point. What it must not do is enter the vapour - the vapour pressure
        ''' the databases carry for these species is an extrapolation far outside its range
        ''' (Iron(II) (ion) comes out at 3.5 bar at 373 K, ahead of water), so it is replaced rather
        ''' than trusted. The temperature derivative of a pinned constant is zero, which is also
        ''' what a non-volatile contributes.
        ''' </remarks>
        Private Function CalcK_NV(PP As PropertyPackages.PropertyPackage, Vx As Double(), Vy As Double(),
                                  T As Double, P As Double, nonvolatile As Boolean()) As Double()
            Return PinNonVolatiles(PP.DW_CalcKvalue(Vx, Vy, T, P), nonvolatile)
        End Function

        ''' <summary>K values from a single composition, with the non-volatile compounds pinned.</summary>
        Private Function CalcK_NV(PP As PropertyPackages.PropertyPackage, Vz As Double(),
                                  T As Double, P As Double, nonvolatile As Boolean()) As Double()
            Return PinNonVolatiles(PP.DW_CalcKvalue(Vz, T, P), nonvolatile)
        End Function

        ''' <summary>
        ''' Pins the K values of the flagged compounds. Not to zero: the flash divides a vapour mole
        ''' fraction by K to get the liquid one, and the ratio of those two vanishing numbers is what
        ''' carries the non-volatile into the liquid, where it belongs.
        ''' </summary>
        Private Function PinNonVolatiles(K As Double(), nonvolatile As Boolean()) As Double()
            If nonvolatile Is Nothing Then Return K
            For i As Integer = 0 To K.Length - 1
                If i < nonvolatile.Length AndAlso nonvolatile(i) Then K(i) = 1.0E-20
            Next
            Return K
        End Function

        ''' <summary>
        ''' Keeps the bubble/dew point acceptance of earlier versions: a Brent exit of Flash_PV_1 reports a
        ''' zero step whether or not the equation holds, and Flash_PV neither retries from the ideal seed,
        ''' nor rejects an unconverged fallback result, nor checks a dew point against the stability of the
        ''' vapour.
        ''' </summary>
        ''' <remarks>
        ''' For the Wang-Henke column solvers only, whose outer loop has come to rely on it: on
        ''' WideBoilingStripper.dwxmz the top stage (no liquid) ends on a stalled bubble point, and with the
        ''' stricter acceptance the column no longer converges.
        ''' </remarks>
        Public Property AcceptStalledSaturationPoint As Boolean = False

        ''' <summary>
        ''' Temperature step still left where a Brent exit of the bubble/dew loop stops.
        ''' </summary>
        ''' <remarks>
        ''' The azeotrope and oscillation exits reported a step of zero whatever Brent found. When the
        ''' bracket holds no root, Brent returns one of its ends and the zero step passed for
        ''' convergence. Zero is kept when the bubble/dew equation holds to the loop tolerance;
        ''' otherwise the remaining Newton step is returned.
        ''' </remarks>
        Private Function BrentExitStep(Ki As Double(), Vx As Double(), Vy As Double(), V As Double, dFdT As Double) As Double
            If AcceptStalledSaturationPoint Then Return 0.0
            Dim res As Double = If(V = 0.0, Ki.MultiplyY(Vx).SumY, Vy.DivideY(Ki).SumY) - 1.0
            If Math.Abs(res) < etol Then Return 0.0
            Dim stp As Double = -res / dFdT
            If Double.IsNaN(stp) OrElse Double.IsInfinity(stp) OrElse Math.Abs(stp) <= 0.01 Then Return 100.0
            Return stp
        End Function

        ''' <summary>
        ''' A dew point checked against the stability of the vapour: at the dew point the vapour of the feed
        ''' composition is on the edge of stability, with its incipient liquid on the tangent plane (tpd = 0)
        ''' and no composition below it. When the check fails, the lowest stationary point of the tangent
        ''' plane distance seeds the K values of another Flash_PV_1 run, and the check is repeated.
        ''' </summary>
        ''' <remarks>
        ''' A mixture with more than one liquid branch has one root of the dew equation per branch. For
        ''' water/n-hexane/methane (0.5/0.3/0.2, Peng-Robinson) the loop reached the hexane-rich root at
        ''' 5 bar (352.8 K, with the vapour already 1.7 below the tangent plane with respect to water; the
        ''' dew point is 401.3 K). At 10 and 50 bar every attempt failed and the Raoult fallback answered
        ''' (438.8 K, and 507.6 K unconverged; the dew points are 425.1 and 494.4 K). At 30 bar the
        ''' azeotrope exit stopped on a liquid with no liquid root, whose K values, taken before the
        ''' composition was updated, satisfied the dew equation (494.2 K, tpd of that liquid 0.2; the dew
        ''' point is 470.0 K). A result that passes is returned as it came, with a zero step when its loop
        ''' ended on a larger one. One that does not, and cannot be replaced within five runs, becomes a
        ''' failure.
        ''' </remarks>
        Private Function DewPointOnStableBranch(Vz As Double(), P As Double, Tstart As Double, result As Object(), PP As PropertyPackages.PropertyPackage) As Object()

            Dim n As Integer = Vz.Length - 1

            'the check works on the whole feed: solids and salts, which Flash_PV_1 keeps out of the
            'vapour, are left to the existing code
            Dim cprops = PP.DW_GetConstantProperties()
            For j = 0 To n
                If Vz(j) > 0.0 AndAlso (cprops(j).IsSolid Or cprops(j).TemperatureOfFusion > 1000.0 Or cprops(j).Normal_Boiling_Point * 0.7 > 1000.0) Then Return result
            Next
            If PP.AUX_IS_SINGLECOMP(Vz) Then Return result

            'log fugacity coefficients on the root of lower Gibbs energy
            Dim lnphi = Function(w As Double(), Tw As Double) As Double()
                            Dim lv = PP.DW_CalcLnFugCoeff(w, Tw, P, State.Vapor)
                            Dim ll = PP.DW_CalcLnFugCoeff(w, Tw, P, State.Liquid)
                            Dim gv, gl As Double
                            For j = 0 To n
                                If w(j) > 0.0 Then
                                    gv += w(j) * lv(j)
                                    gl += w(j) * ll(j)
                                End If
                            Next
                            Return If(gl <= gv, ll, lv)
                        End Function

            'the mole-fraction average of the saturation temperatures, the seed of earlier versions: below
            'the dew point, where the vapour is unstable and the incipient liquid is a stationary point
            Dim Tlow As Double = 0.0
            For j = 0 To n
                Tlow += Vz(j) * PP.AUX_TSATi(P, j)
            Next

            Dim tol As Double = 10 * etol
            Dim current As Object() = result
            Dim T As Double = Tstart
            If result.Count > 1 Then T = Convert.ToDouble(result(4))
            Dim triedlow As Boolean = False
            If T = 0.0 Then
                T = Tlow
                triedlow = True
            End If

            For hop As Integer = 0 To 4

                If Double.IsNaN(T) OrElse Double.IsInfinity(T) OrElse T <= 0.0 Then Exit For

                'tangent plane of the vapour at T, and the distance of a composition from it
                Dim Tp As Double = T
                Dim lnz = lnphi(Vz, Tp)
                Dim tpd = Function(w0 As Double()) As Double
                              Dim w = w0.NormalizeY()
                              Dim lnw = lnphi(w, Tp)
                              Dim s As Double = 0.0
                              For j = 0 To n
                                  If Vz(j) > 0.0 AndAlso w(j) > 0.0 Then s += w(j) * (Log(w(j)) + lnw(j) - Log(Vz(j)) - lnz(j))
                              Next
                              Return s
                          End Function

                'stationary points of the tangent plane distance
                Dim cands As New List(Of Double())
                Dim tpds As New List(Of Double)
                Dim st As Object() = StabTest(T, P, Vz, PP.RET_VTC(), PP)
                If Not st(0) Then
                    Dim est As Double(,) = st(1)
                    For k = 0 To est.GetLength(0) - 1
                        Dim w As Double() = New Double(n) {}
                        For j = 0 To n
                            w(j) = est(k, j)
                        Next
                        w = w.NormalizeY()
                        cands.Add(w)
                        tpds.Add(tpd(w))
                    Next
                End If
                Dim tpdmin As Double = If(tpds.Count > 0, tpds.Min, 0.0)

                If current.Count > 1 AndAlso Math.Abs(tpd(DirectCast(current(2), Double()))) < tol AndAlso tpdmin > -tol Then
                    'a dew point, whatever the last step of its loop was
                    If Math.Abs(Convert.ToDouble(current(11))) > 0.01 Then current(11) = 0.0
                    Return current
                End If

                'seed: the most negative stationary point, or the least positive one when the vapour is
                'stable (T above the dew point), among those clearly apart from the vapour
                Dim seed As Double() = Nothing
                Dim seedtpd As Double = Double.MaxValue
                For k = 0 To cands.Count - 1
                    If cands(k).SubtractY(Vz).AbsSumY > 0.1 AndAlso tpds(k) < seedtpd Then
                        seed = cands(k)
                        seedtpd = tpds(k)
                    End If
                Next
                If seed Is Nothing Then
                    'T is too far above the dew point for a liquid-like stationary point: start again below it
                    If triedlow Then Exit For
                    T = Tlow
                    triedlow = True
                    current = New Object() {-1}
                    Continue For
                End If

                Dim Ki(n) As Double
                For j = 0 To n
                    Ki(j) = If(Vz(j) > 0.0 AndAlso seed(j) > 0.0, Vz(j) / seed(j), 1.0)
                Next

                current = Flash_PV_1(Vz, P, 1.0, T, PP, True, Ki)
                If current.Count = 1 Then Exit For
                T = current(4)

            Next

            Return New Object() {-1}

        End Function

        ''' <summary>
        ''' Set by NestedLoops3PV3, which takes over the results this class cannot verify (an answer of the ideal-solution
        ''' fallback, or a vapour fraction between 0 and 1 that is no two-phase state of the model) as estimates for its
        ''' own paths, as it did before these checks existed. The guard against a negative extrapolated temperature is off
        ''' in this mode too: the flash keeps failing where it failed before, where the unchecked fallback would answer.
        ''' </summary>
        Friend Property CheckedByCaller As Boolean = False

        ''' <summary>
        ''' An instance that runs the checks below (SaturationPointHolds, IdealResultHolds) for NestedLoops2, with its
        ''' flash settings and loop tolerance.
        ''' </summary>
        Friend Shared Function ForChecks(settings As Dictionary(Of Interfaces.Enums.FlashSetting, String), tol As Double) As NestedLoops
            Return New NestedLoops With {.FlashSettings = settings, .etol = tol}
        End Function

        ''' <summary>
        ''' Whether the checks below apply: to an equation of state, a corresponding-states or an activity-coefficient
        ''' package whose K values come from its fugacity coefficients, and not to a single compound, nor to a feed with
        ''' solids or salts, which Flash_PV_1 keeps out of the vapour on another basis.
        ''' </summary>
        Private Function SaturationCheckApplies(Vz As Double(), PP As PropertyPackages.PropertyPackage) As Boolean
            If Not (PP.PackageType = PropertyPackages.PackageType.EOS OrElse PP.PackageType = PropertyPackages.PackageType.CorrespondingStates OrElse
                    PP.PackageType = PropertyPackages.PackageType.ActivityCoefficient) OrElse PP.OverrideKvalFugCoeff Then Return False
            Dim cprops = PP.DW_GetConstantProperties()
            For j = 0 To Vz.Length - 1
                If Vz(j) > 0.0 AndAlso (cprops(j).IsSolid Or cprops(j).TemperatureOfFusion > 1000.0 Or cprops(j).Normal_Boiling_Point * 0.7 > 1000.0) Then Return False
            Next
            Return Not PP.AUX_IS_SINGLECOMP(Vz)
        End Function

        ''' <summary>
        ''' True for a bubble point result whose equation holds at the returned point: sum K x = 1 to the loop
        ''' tolerance over the compounds not declared solid, with the K values and liquid it returns. As
        ''' NestedLoops2.StalledSaturationPoint reads a result.
        ''' </summary>
        Private Function BubblePointEquationHolds(result As Object(), PP As PropertyPackages.PropertyPackage) As Boolean
            If result.Length < 12 Then Return False
            Dim K = DirectCast(result(6), Double()), x = DirectCast(result(2), Double())
            Dim cprops = PP.DW_GetConstantProperties()
            Dim s, xs As Double
            For i = 0 To K.Length - 1
                If Not cprops(i).IsSolid Then
                    s += K(i) * x(i)
                    xs += x(i)
                End If
            Next
            If Not xs > 0.0 Then Return False
            Return Math.Abs(s / xs - 1.0) < etol
        End Function

        ''' <summary>
        ''' True when a bubble (V = 0) or dew (V = 1) point is a saturation point of the model: the returned incipient
        ''' phase lies on the tangent plane of the feed (tpd within 10 etol, each composition on its root of lower Gibbs
        ''' energy), and no stationary point of the tangent plane distance lies below it. The test of
        ''' DewPointOnStableBranch, for a result that is not re-seeded.
        ''' </summary>
        Friend Function SaturationPointHolds(Vz As Double(), P As Double, V As Double, result As Object(), PP As PropertyPackages.PropertyPackage) As Boolean

            If result.Count < 7 OrElse Not (V = 0.0 OrElse V = 1.0) OrElse Not SaturationCheckApplies(Vz, PP) Then Return False
            'phases next to each other (y/x within 0.21 of 1, the trivial solution as Flash_PV takes it; within 0.01
            'with an activity-coefficient package), or equal after an azeotrope exit: the tangent plane cannot tell
            Dim x0 As Double() = result(2), y0 As Double() = result(3)
            Dim Kxy(Vz.Length - 1) As Double
            For j = 0 To Vz.Length - 1
                Kxy(j) = If(x0(j) > 0.0, y0(j) / x0(j), 1.0)
            Next
            If PP.AUX_CheckTrivial(Kxy, If(PP.PackageType = PropertyPackages.PackageType.ActivityCoefficient, 0.01, 0.21), Vz) Then Return False

            Dim n As Integer = Vz.Length - 1
            Dim T As Double = Convert.ToDouble(result(4))
            If Double.IsNaN(T) OrElse Double.IsInfinity(T) OrElse T <= 0.0 Then Return False

            Dim lnphi = Function(w As Double()) As Double()
                            Dim lv = PP.DW_CalcLnFugCoeff(w, T, P, State.Vapor)
                            Dim ll = PP.DW_CalcLnFugCoeff(w, T, P, State.Liquid)
                            Dim gv, gl As Double
                            For j = 0 To n
                                If w(j) > 0.0 Then
                                    gv += w(j) * lv(j)
                                    gl += w(j) * ll(j)
                                End If
                            Next
                            Return If(gl <= gv, ll, lv)
                        End Function

            Dim lnz = lnphi(Vz)
            Dim tpd = Function(w0 As Double()) As Double
                          Dim w = w0.NormalizeY()
                          Dim lnw = lnphi(w)
                          Dim s As Double = 0.0
                          For j = 0 To n
                              If Vz(j) > 0.0 AndAlso w(j) > 0.0 Then s += w(j) * (Log(w(j)) + lnw(j) - Log(Vz(j)) - lnz(j))
                          Next
                          Return s
                      End Function

            Dim tol As Double = 10 * etol
            Dim tpdw As Double = tpd(DirectCast(If(V = 0.0, result(3), result(2)), Double()))
            If Not (Math.Abs(tpdw) < tol) Then Return False

            Dim st As Object() = StabTest(T, P, Vz, PP.RET_VTC(), PP)
            If Not st(0) Then
                Dim est As Double(,) = st(1)
                For k = 0 To est.GetLength(0) - 1
                    Dim w(n) As Double
                    For j = 0 To n
                        w(j) = est(k, j)
                    Next
                    If tpd(w) < -tol Then Return False
                Next
            End If

            Return True

        End Function

        ''' <summary>
        ''' Whether the answer of the ideal-solution fallback holds for the model: a bubble or dew point that is one of
        ''' the model, or a two-phase state of the model. Feeds outside the saturation-point check keep the answer.
        ''' </summary>
        Friend Function IdealResultHolds(Vz As Double(), P As Double, V As Double, result As Object(), PP As PropertyPackages.PropertyPackage) As Boolean
            If Not SaturationCheckApplies(Vz, PP) Then Return True
            If V = 0.0 OrElse V = 1.0 Then Return SaturationPointHolds(Vz, P, V, result, PP)
            Return TwoPhaseResultHolds(Vz, P, result, PP)
        End Function

        ''' <summary>
        ''' True when a result between the bubble and dew points is a two-phase state of the model: the phases close
        ''' the material balance of the feed, have equal fugacities, and, with an equation of state, each lies on its
        ''' own root of lower Gibbs energy (a "vapour" held on the vapour root of a liquid-like composition is none).
        ''' </summary>
        Private Function TwoPhaseResultHolds(Vz As Double(), P As Double, result As Object(), PP As PropertyPackages.PropertyPackage) As Boolean

            If result.Count < 5 Then Return False
            If Not SaturationCheckApplies(Vz, PP) Then Return True
            Dim n As Integer = Vz.Length - 1
            Dim T As Double = Convert.ToDouble(result(4))
            If Double.IsNaN(T) OrElse Double.IsInfinity(T) OrElse T <= 0.0 Then Return False
            Dim L As Double = Convert.ToDouble(result(0)), Vv As Double = Convert.ToDouble(result(1))
            Dim x As Double() = result(2), y As Double() = result(3)

            Dim lx = PP.DW_CalcLnFugCoeff(x, T, P, State.Liquid)
            Dim ly = PP.DW_CalcLnFugCoeff(y, T, P, State.Vapor)
            Dim mb, fres As Double
            For j = 0 To n
                If Vz(j) > 0.0 Then
                    mb = Math.Max(mb, Math.Abs(L * x(j) + Vv * y(j) - Vz(j)))
                    If x(j) > 0.0 AndAlso y(j) > 0.0 Then fres += 0.5 * (x(j) + y(j)) * Math.Abs(Log(x(j)) + lx(j) - Log(y(j)) - ly(j))
                End If
            Next
            If Not (mb < 10 * etol AndAlso fres < 10 * etol) Then Return False

            If PP.PackageType = PropertyPackages.PackageType.EOS Then
                Dim yl = PP.DW_CalcLnFugCoeff(y, T, P, State.Liquid)
                Dim xv = PP.DW_CalcLnFugCoeff(x, T, P, State.Vapor)
                Dim gyv, gyl, gxl, gxv As Double
                For j = 0 To n
                    If y(j) > 0.0 Then
                        gyv += y(j) * ly(j)
                        gyl += y(j) * yl(j)
                    End If
                    If x(j) > 0.0 Then
                        gxl += x(j) * lx(j)
                        gxv += x(j) * xv(j)
                    End If
                Next
                If gyv > gyl + etol OrElse gxl > gxv + etol Then Return False
            End If

            Return True

        End Function

        ''' <summary>
        ''' Saturation temperature of a mixture that passes the single-compound test, at the vapour
        ''' fraction given. The mole fraction average of the saturation temperatures is only a first
        ''' value, and the K values the routine holds at that point are those of its starting
        ''' temperature or the estimates the caller handed in. This solves the same equation as the
        ''' general path for T, with the K values of the model at T, so that the two paths meet at the
        ''' threshold and the K values belong to the temperature returned. A column stage of nearly
        ''' pure water otherwise came back at its boiling point with K = 0.78 for water, the value of
        ''' the estimate, and the bubble point solver settled on a profile that did not close the mass
        ''' balance.
        ''' </summary>
        Friend Shared Function SingleCompoundSaturationT(PP As PropertyPackages.PropertyPackage, Vz As Double(), P As Double, V As Double, T As Double,
                                                         ByRef Ki As Double(), ByRef Vx As Double(), ByRef Vy As Double(),
                                                         nonvolatile As Boolean()) As Double

            Dim n As Integer = Vz.Length - 1
            Dim Kl As Double() = Ki, xl As Double() = Vx, yl As Double() = Vy

            Dim fsat As Func(Of Double, Double) =
                Function(Tx As Double) As Double
                    Dim Ksat As Double() = PP.DW_CalcKvalue(xl, yl, Tx, P)
                    Dim fv As Double = 0.0
                    For k As Integer = 0 To n
                        If nonvolatile IsNot Nothing AndAlso nonvolatile(k) Then
                            Kl(k) = 1.0E-20
                        ElseIf Not Double.IsNaN(Ksat(k)) AndAlso Not Double.IsInfinity(Ksat(k)) AndAlso Ksat(k) > 0.0 Then
                            Kl(k) = Ksat(k)
                        End If
                        If Vz(k) <> 0 Then
                            yl(k) = Vz(k) * Kl(k) / ((Kl(k) - 1) * V + 1)
                            If Double.IsInfinity(yl(k)) Then yl(k) = 0.0#
                            xl(k) = yl(k) / Kl(k)
                            fv += Vz(k) * (Kl(k) - 1) / ((Kl(k) - 1) * V + 1)
                        Else
                            yl(k) = 0
                            xl(k) = 0
                        End If
                    Next
                    xl = xl.NormalizeY()
                    yl = yl.NormalizeY()
                    Return fv
                End Function

            Dim Ta As Double = T, fa As Double = fsat(Ta)
            Dim Tb As Double = T + 0.05, fb As Double = fsat(Tb)
            For it As Integer = 1 To 30
                If Double.IsNaN(fa) OrElse Double.IsNaN(fb) OrElse fb = fa Then Exit For
                Dim Tn As Double = Tb - fb * (Tb - Ta) / (fb - fa)
                If Double.IsNaN(Tn) OrElse Math.Abs(Tn - T) > 5.0 Then Exit For
                Ta = Tb : fa = fb
                Tb = Tn : fb = fsat(Tb)
                If Math.Abs(fb) < 0.0000000001 Then Exit For
            Next
            If Not Double.IsNaN(fb) AndAlso Math.Abs(fb) < 0.000001 Then
                T = Tb
            Else
                ' no root close to the first value: keep it, with the K values evaluated there
                fsat(T)
            End If

            Ki = Kl : Vx = xl : Vy = yl

            Return T

        End Function

        ''' <summary>
        ''' Saturation pressure of a mixture that passes the single-compound test, at the vapour
        ''' fraction given: the counterpart of SingleCompoundSaturationT for a temperature specification.
        ''' The mole fraction average of the vapour pressures is the first value.
        ''' </summary>
        Friend Shared Function SingleCompoundSaturationP(PP As PropertyPackages.PropertyPackage, Vz As Double(), T As Double, V As Double, P As Double,
                                                         ByRef Ki As Double(), ByRef Vx As Double(), ByRef Vy As Double()) As Double

            Dim n As Integer = Vz.Length - 1
            Dim Kl As Double() = Ki, xl As Double() = Vx, yl As Double() = Vy

            If Double.IsNaN(P) OrElse P <= 0.0 Then Return P

            Dim fsat As Func(Of Double, Double) =
                Function(Px As Double) As Double
                    Dim Ksat As Double() = PP.DW_CalcKvalue(xl, yl, T, Px)
                    Dim fv As Double = 0.0
                    For k As Integer = 0 To n
                        If Not Double.IsNaN(Ksat(k)) AndAlso Not Double.IsInfinity(Ksat(k)) AndAlso Ksat(k) > 0.0 Then
                            Kl(k) = Ksat(k)
                        End If
                        If Vz(k) <> 0 Then
                            yl(k) = Vz(k) * Kl(k) / ((Kl(k) - 1) * V + 1)
                            If Double.IsInfinity(yl(k)) Then yl(k) = 0.0#
                            xl(k) = yl(k) / Kl(k)
                            fv += Vz(k) * (Kl(k) - 1) / ((Kl(k) - 1) * V + 1)
                        Else
                            yl(k) = 0
                            xl(k) = 0
                        End If
                    Next
                    xl = xl.NormalizeY()
                    yl = yl.NormalizeY()
                    Return fv
                End Function

            Dim Pa As Double = P, fa As Double = fsat(Pa)
            Dim Pb As Double = P * 1.0005, fb As Double = fsat(Pb)
            For it As Integer = 1 To 30
                If Double.IsNaN(fa) OrElse Double.IsNaN(fb) OrElse fb = fa Then Exit For
                Dim Pn As Double = Pb - fb * (Pb - Pa) / (fb - fa)
                If Double.IsNaN(Pn) OrElse Math.Abs(Pn - P) > 0.05 * P Then Exit For
                Pa = Pb : fa = fb
                Pb = Pn : fb = fsat(Pb)
                If Math.Abs(fb) < 0.0000000001 Then Exit For
            Next

            Dim Pout As Double = P
            If Not Double.IsNaN(fb) AndAlso Math.Abs(fb) < 0.000001 Then
                Pout = Pb
            Else
                ' no root close to the first value: keep it, with the K values evaluated there
                fsat(P)
            End If

            Ki = Kl : Vx = xl : Vy = yl

            Return Pout

        End Function

        Public Function Flash_PV_1(ByVal Vz2 As Double(), ByVal P As Double, ByVal V As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing, Optional OldTempEstimation As Boolean = False) As Object

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PV", Name & " (PV Flash)", "Pressure/Vapor Fraction Flash Algorithm Routine", True)

            IObj?.Paragraphs.Add("This routine calculates the temperature at which the specified mixture composition finds itself in vapor-liquid equilibrium with a vapor phase mole fraction equal to V at the specified P.")

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))

            IObj?.Paragraphs.Add(String.Format("Pressure: {0} Pa", P))
            IObj?.Paragraphs.Add(String.Format("Vapor Mole Fraction: {0} ", V))
            IObj?.Paragraphs.Add(String.Format("Compounds: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz2.ToMathArrayString))

            Dim i, n, ecount As Integer
            Dim d1, d2 As Date, dt As TimeSpan
            Dim L, Lf, Vf, T, deltaT, deltaT_ant, epsilon, df, maxdT As Double
            Dim e1 As Double

            d1 = Date.Now

            etol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_External_Loop_Tolerance).ToDoubleFromInvariant
            maxit_e = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_External_Iterations)
            itol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Internal_Loop_Tolerance).ToDoubleFromInvariant
            maxit_i = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_Internal_Iterations)

            epsilon = Me.FlashSettings(Interfaces.Enums.FlashSetting.PVFlash_TemperatureDerivativeEpsilon).ToDoubleFromInvariant
            df = Me.FlashSettings(Interfaces.Enums.FlashSetting.PVFlash_FixedDampingFactor).ToDoubleFromInvariant
            maxdT = Me.FlashSettings(Interfaces.Enums.FlashSetting.PVFlash_MaximumTemperatureChange).ToDoubleFromInvariant

            Dim fpstencil As Boolean = FlashSettings(Interfaces.Enums.FlashSetting.PVFlash_FivePointStencilNumericalDerivative)

            n = Vz2.Length - 1

            PP = PP
            Vf = V
            L = 1 - V
            Lf = 1 - Vf

            Dim S, Vz(n), Vs(n), Vx(n), Vy(n), Vx_ant(n), Vy_ant(n), Vp(n), Ki(n), fi(n), dVxy(n) As Double
            Dim Vt(n), VTc(n), dFdT, Tsat(n) As Double

            Vz = Vz2.Clone()

            Dim cprops = PP.DW_GetConstantProperties()

            Dim nonvolatile(n) As Boolean

            For i = 0 To n
                Tsat(i) = PP.AUX_TSATi(P, i)
                If cprops(i).IsSolid Then
                    'declared solid: not part of the liquid solution, so leave it out of the
                    'calculation entirely and fold it back in once the equilibrium is solved.
                    Vs(i) = Vz2(i)
                    Vz(i) = 0.0
                ElseIf cprops(i).TemperatureOfFusion > 1000.0 Or cprops(i).Normal_Boiling_Point * 0.7 > 1000.0 Then
                    'A salt or an ion. It cannot enter the vapour, but it is dissolved in the liquid
                    'and so it stays in the equilibrium basis. Taking it out of the basis instead
                    'made a 2 mol-% brine look like pure water: the reduced mixture passed
                    'AUX_IS_SINGLECOMP, the flash returned the boiling point of water with no
                    'boiling-point rise, and the vapour and liquid amounts came back on two
                    'different bases and added up to 1 + S. Every one of the 50 compounds this
                    'catches in the shipped databases is a salt or an ion.
                    nonvolatile(i) = True
                End If
            Next

            S = Vs.SumY()

            If S > 0.0 Then
                Vs = Vs.NormalizeY()
                Vz = Vz.NormalizeY()
            End If

            ' Whatever was declared solid above has been taken out of the basis, and the basis
            ' renormalised, so the specified vapour fraction - which the caller means as a fraction
            ' of the WHOLE mixture - has to be expressed on that basis too, and the answer scaled
            ' back to the original one when the phases are recombined further down. Without the
            ' conversion the vapour fraction came back on the reduced basis while the liquid
            ' fraction came back on the full one, and the two added up to 1 + S. Asking for more
            ' vapour than there is volatile material is not something the equilibrium can deliver,
            ' so the request is capped there.
            Dim SolidFreeBasis As Double = 1.0 - S
            If S > 0.0 And SolidFreeBasis > 0.0 Then
                V = Math.Min(V / SolidFreeBasis, 1.0)
                L = 1 - V
            End If

            VTc = PP.RET_VTC()
            fi = Vz.Clone

            If Tref = 0.0# Then
                If OldTempEstimation Then
                    i = 0
                    Tref = 0.0#
                    Do
                        Tref += Vz(i) * PP.AUX_TSATi(P, i)
                        i += 1
                    Loop Until i = n + 1
                Else
                    ' Solve the ideal-K Rachford-Rice equation for T at the specified vapour
                    ' fraction. This seeds the Newton loop from the actual ideal flash/saturation
                    ' temperature instead of the extrapolated Tsat of a component that is
                    ' supercritical at P, which for a wide-boiling natural gas near its dew point
                    ' can be hundreds of kelvin too high and leaves the loop diverging to NaN.
                    Tref = EstimatePVTemperature(Vz, P, V, PP, Tsat)
                End If
            End If

            T = Tref

            'Calculate Ki`s

            If Not ReuseKI Then
                i = 0
                Do
                    IObj?.SetCurrent
                    Vp(i) = PP.AUX_PVAPi(i, T)
                    Ki(i) = Vp(i) / P
                    If Double.IsNaN(Ki(i)) Or Double.IsInfinity(Ki(i)) Then Ki(i) = 1.0E+20
                    If nonvolatile(i) Then Ki(i) = 1.0E-20
                    i += 1
                Loop Until i = n + 1
            Else
                If Not PP.AUX_CheckTrivial(PrevKi, 0.01, Vz) And Not Double.IsNaN(PrevKi(0)) Then
                    For i = 0 To n
                        IObj?.SetCurrent
                        Ki(i) = PrevKi(i)
                        If Double.IsNaN(Ki(i)) Or Double.IsInfinity(Ki(i)) Then Ki(i) = 1.0E+20
                        If nonvolatile(i) Then Ki(i) = 1.0E-20
                    Next
                Else
                    i = 0
                    Do
                        IObj?.SetCurrent
                        Vp(i) = PP.AUX_PVAPi(i, T)
                        Ki(i) = Vp(i) / P
                        If Double.IsNaN(Ki(i)) Or Double.IsInfinity(Ki(i)) Then Ki(i) = 1.0E+20
                        If nonvolatile(i) Then Ki(i) = 1.0E-20
                        i += 1
                    Loop Until i = n + 1
                End If
            End If

            IObj?.Paragraphs.Add(String.Format("Initial estimates for T: {0} K", T))
            IObj?.Paragraphs.Add(String.Format("Initial estimates for K: {0}", Ki.ToMathArrayString))

            i = 0
            Do
                If Vz(i) <> 0 Then
                    Vy(i) = Vz(i) * Ki(i) / ((Ki(i) - 1) * V + 1)
                    If Double.IsInfinity(Vy(i)) Then Vy(i) = 0.0#
                    Vx(i) = Vy(i) / Ki(i)
                Else
                    Vy(i) = 0
                    Vx(i) = 0
                End If
                i += 1
            Loop Until i = n + 1

            Vx = Vx.NormalizeY()
            Vy = Vy.NormalizeY()

            IObj?.Paragraphs.Add(String.Format("Initial estimates for x: {0}", Vx.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Initial estimates for y: {0}", Vy.ToMathArrayString))

            If PP.AUX_IS_SINGLECOMP(Vz) Then

                WriteDebugInfo("PV Flash [NL]: Converged in 1 iteration.")
                T = 0
                For i = 0 To n
                    IObj?.SetCurrent
                    T += Vz(i) * PP.AUX_TSATi(P, i)
                Next
                IObj?.Close()
                If Vz.Count = 1 Then
                    Vx = New Double() {1.0}
                    Vy = New Double() {1.0}
                    Ki = New Double() {1.0}
                Else
                    ' temperature and K values from the model: see SingleCompoundSaturationT
                    T = SingleCompoundSaturationT(PP, Vz, P, V, T, Ki, Vx, Vy, nonvolatile)
                End If

                If S > 0 Then

                    ' Back to the original basis: the vapour and the liquid the equilibrium
                    ' returned are fractions of the solid-free part, which is (1 - S) of the whole.
                    Dim VnL = Vx.MultiplyConstY(L * SolidFreeBasis)
                    Dim VnV = Vy.MultiplyConstY(V * SolidFreeBasis)
                    Dim VnS = Vs.MultiplyConstY(S)

                    V = V * SolidFreeBasis
                    L = VnL.AddY(VnS).SumY

                    Vx = VnL.AddY(VnS).MultiplyConstY(1 / (L + 0.0000000001))

                    For i = 0 To n
                        If Vs(i) > 0.0 Then Ki(i) = 1.0E-20 / Vx(i)
                    Next

                End If

                Return New Object() {L, V, Vx, Vy, T, 0, Ki, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector, 0.0}

            End If

            Dim marcador3, marcador2, marcador As Integer
            Dim stmp4_ant, stmp4, Tant, fval, fval_ant As Double

            Dim K1(n), K2(n), K3(n), K4(n), dKdT(n) As Double

            Dim xvals, fvals As New List(Of Double)

            If V = 1.0# Or V = 0.0# Then

                If V = 1.0 Then
                    IObj?.Paragraphs.Add("This is a dew point calculation (V = 1).")
                Else
                    IObj?.Paragraphs.Add("This is a bubble point calculation (V = 0).")
                End If

                ecount = 0
                Do

                    IObj?.SetCurrent

                    Dim IObj2 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                    Inspector.Host.CheckAndAdd(IObj2, "", "Flash_PV", "PV Flash Newton Iteration", "Pressure-Vapor Fraction Flash Algorithm Convergence Iteration Step")

                    IObj2?.Paragraphs.Add(String.Format("This is the Newton convergence loop iteration #{0}. DWSIM will use the current values of T, y and x to calculate fugacity coefficients and update K using the Property Package rigorous models.", ecount))

                    IObj2?.SetCurrent()

                    IObj2?.Paragraphs.Add(String.Format("Tentative temperature value: {0} K", T))

                    marcador3 = 0

                    Dim cont_int = 0
                    Do

                        IObj2?.SetCurrent

                        Dim IObj3 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                        Inspector.Host.CheckAndAdd(IObj3, "", "Flash_PV", "PV Flash Inner Iteration", "Pressure-Vapor Fraction Flash Algorithm Convergence Inner Iteration Step")

                        IObj3?.Paragraphs.Add(String.Format("This is the inner convergence loop iteration #{0}. DWSIM will use the current value of T to converge x and y.", ecount))

                        IObj3?.SetCurrent()

                        IObj3?.Paragraphs.Add(String.Format("Tentative value for K: {0}", Ki.ToMathArrayString))

                        If PP.ShouldUseKvalueMethod2 Then
                            Ki = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T, P, nonvolatile)
                        Else
                            Ki = CalcK_NV(PP, Vx, Vy, T, P, nonvolatile)
                        End If

                        marcador = 0
                        If Math.Abs(stmp4_ant) > 1.0E-20 Then marcador = 1

                        stmp4_ant = stmp4

                        If V = 0.0 Then
                            stmp4 = Ki.MultiplyY(Vx).SumY
                        Else
                            stmp4 = Vy.DivideY(Ki).SumY
                        End If

                        If V = 0.0 Then
                            Vy_ant = Vy.Clone
                            Vy = Ki.MultiplyY(Vx).MultiplyConstY(1.0 / stmp4)
                        Else
                            Vx_ant = Vx.Clone
                            Vx = Vy.DivideY(Ki).MultiplyConstY(1.0 / stmp4)
                        End If

                        marcador2 = 0
                        If marcador = 1 Then
                            If V = 0.0 Then
                                If Vy.SubtractY(Vy_ant).AbsSumY < 0.001 Then
                                    marcador2 = 1
                                End If
                            Else
                                If Vx.SubtractY(Vx_ant).AbsSumY < 0.001 Then
                                    marcador2 = 1
                                End If
                            End If
                        End If

                        cont_int = cont_int + 1

                        IObj3?.Paragraphs.Add(String.Format("Updated x: {0}", Vx.ToMathArrayString))
                        IObj3?.Paragraphs.Add(String.Format("Updated y: {0}", Vy.ToMathArrayString))

                        IObj3?.Close()

                    Loop Until marcador2 = 1 Or Double.IsNaN(stmp4) Or cont_int > maxit_i

                    IObj2?.Paragraphs.Add(String.Format("Updated x: {0}", Vx.ToMathArrayString))
                    IObj2?.Paragraphs.Add(String.Format("Updated y: {0}", Vy.ToMathArrayString))

                    If PP.ImplementsAnalyticalDerivatives Then
                        dKdT = PP.DW_CalcdKdT(Vx, Vy, T, P)
                    Else
                        If Settings.EnableParallelProcessing Then
                            If fpstencil Then
                                Dim task1 = TaskHelper.Run(Sub()
                                                               If PP.ShouldUseKvalueMethod2 Then
                                                                   K1 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T - 2 * epsilon, P, nonvolatile)
                                                               Else
                                                                   K1 = CalcK_NV(PP, Vx, Vy, T - 2 * epsilon, P, nonvolatile)
                                                               End If
                                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                                Dim task2 = TaskHelper.Run(Sub()
                                                               If PP.ShouldUseKvalueMethod2 Then
                                                                   K2 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T - epsilon, P, nonvolatile)
                                                               Else
                                                                   K2 = CalcK_NV(PP, Vx, Vy, T - epsilon, P, nonvolatile)
                                                               End If
                                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                                Dim task3 = TaskHelper.Run(Sub()
                                                               If PP.ShouldUseKvalueMethod2 Then
                                                                   K3 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T + epsilon, P, nonvolatile)
                                                               Else
                                                                   K3 = CalcK_NV(PP, Vx, Vy, T + epsilon, P, nonvolatile)
                                                               End If
                                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                                Dim task4 = TaskHelper.Run(Sub()
                                                               If PP.ShouldUseKvalueMethod2 Then
                                                                   K4 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T + 2 * epsilon, P, nonvolatile)
                                                               Else
                                                                   K4 = CalcK_NV(PP, Vx, Vy, T + 2 * epsilon, P, nonvolatile)
                                                               End If
                                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                                Task.WaitAll(task1, task2, task3, task4)
                                dKdT = K1.AddY(K2.MultiplyConstY(-8)).AddY(K3.MultiplyConstY(8).AddY(K4.MultiplyConstY(-1))).MultiplyConstY(1 / (12 * epsilon))
                            Else
                                Dim task1 = TaskHelper.Run(Sub()
                                                               If PP.ShouldUseKvalueMethod2 Then
                                                                   K1 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T - epsilon, P, nonvolatile)
                                                               Else
                                                                   K1 = CalcK_NV(PP, Vx, Vy, T - epsilon, P, nonvolatile)
                                                               End If
                                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                                Dim task2 = TaskHelper.Run(Sub()
                                                               If PP.ShouldUseKvalueMethod2 Then
                                                                   K2 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T + epsilon, P, nonvolatile)
                                                               Else
                                                                   K2 = CalcK_NV(PP, Vx, Vy, T + epsilon, P, nonvolatile)
                                                               End If
                                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                                Task.WaitAll(task1, task2)
                                dKdT = K2.SubtractY(K1).MultiplyConstY(1 / (2 * epsilon))
                            End If
                        Else
                            IObj?.SetCurrent
                            If PP.ShouldUseKvalueMethod2 Then
                                K1 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T - epsilon, P, nonvolatile)
                            Else
                                K1 = CalcK_NV(PP, Vx, Vy, T - epsilon, P, nonvolatile)
                            End If
                            IObj?.SetCurrent
                            If PP.ShouldUseKvalueMethod2 Then
                                K2 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T + epsilon, P, nonvolatile)
                            Else
                                K2 = CalcK_NV(PP, Vx, Vy, T + epsilon, P, nonvolatile)
                            End If
                            dKdT = K2.SubtractY(K1).MultiplyConstY(1 / (2 * epsilon))
                        End If
                    End If

                    IObj2?.Paragraphs.Add(String.Format("K: {0}", Ki.ToMathArrayString))

                    IObj2?.Paragraphs.Add(String.Format("dK/dT: {0}", dKdT.ToMathArrayString))

                    fval_ant = fval
                    fval = stmp4 - 1

                    xvals.Add(T)
                    fvals.Add(fval)

                    If Math.Abs(fval) < etol And ecount > 5 Then
                        Exit Do
                    End If

                    ecount += 1

                    If V = 0 Then
                        dFdT = Vx.MultiplyY(dKdT).SumY
                    Else
                        dFdT = -Vy.DivideY(Ki).DivideY(Ki).MultiplyY(dKdT).SumY
                    End If

                    Tant = T
                    deltaT_ant = deltaT

                    ' Adaptive damping: reduce damping factor when oscillation is detected (sign change)
                    Dim currentDf As Double = df
                    If ecount > 1 AndAlso Math.Sign(fval) <> Math.Sign(fval_ant) Then
                        currentDf = df * 0.5
                    End If

                    deltaT = -currentDf * fval / dFdT

                    ' Progressive deltaT limiting: scale max step down with iteration count
                    Dim currentMaxdT As Double = maxdT / (1.0 + Math.Floor(ecount / 10.0))
                    If Math.Abs(deltaT) > currentMaxdT Then
                        deltaT = Math.Sign(deltaT) * currentMaxdT
                    End If

                    IObj2?.Paragraphs.Add(String.Format("Temperature error: {0} K", deltaT))

                    For i = 0 To n
                        dVxy(i) = Math.Abs(Vx(i) - Vy(i))
                    Next

                    If dVxy.Sum < 0.01 * (n + 1) And ecount > 20 And Not CalculatingAzeotrope Then
                        'azeotrope detected
                        If Vx.Length = 2 Then
                            'binary azeotrope - use interpolation method
                            T = Flash_PV_Azeotrope_Temperature(Vz, P, V, Tref, PP, ReuseKI, PrevKi)
                            If V = 0 Then
                                Vy = Vx.Clone()
                            Else
                                Vx = Vy.Clone()
                            End If
                            'The interpolated temperature stands only if the bubble/dew equation holds there with y = x.
                            'Fugacity coefficients are used directly: DW_CalcKvalue replaces K values within 0.01 of 1,
                            'which is what an equation-of-state azeotrope has, by the Wilson estimate.
                            If AcceptStalledSaturationPoint Then
                                deltaT = 0
                            ElseIf Double.IsNaN(T) OrElse Double.IsInfinity(T) OrElse T <= 0.0 Then
                                deltaT = 100
                            Else
                                Dim Kaz = PinNonVolatiles(PP.DW_CalcFugCoeff(Vx, T, P, State.Liquid).DivideY(PP.DW_CalcFugCoeff(Vy, T, P, State.Vapor)), nonvolatile)
                                deltaT = BrentExitStep(Kaz, Vx, Vy, V, dFdT)
                            End If
                            Exit Do
                        ElseIf xvals.Count >= 2 Then
                            'multicomponent azeotrope - use Brent bracketing on accumulated data
                            Dim Tmin As Double = xvals.Min
                            Dim Tmax As Double = xvals.Max
                            If Tmin < Tmax Then
                                Dim bmin As New Brent
                                T = bmin.BrentOpt2(Tmin, Tmax, 500, etol, 100,
                                    Function(tval)
                                        Dim Kitmp = CalcK_NV(PP, Vx, Vy, tval, P, nonvolatile)
                                        If V = 0 Then
                                            Return Kitmp.MultiplyY(Vx).SumY - 1.0
                                        Else
                                            Return Vy.DivideY(Kitmp).SumY - 1.0
                                        End If
                                    End Function)
                                Ki = CalcK_NV(PP, Vx, Vy, T, P, nonvolatile)
                                If V = 0 Then
                                    Vy = Ki.MultiplyY(Vx).NormalizeY()
                                Else
                                    Vx = Vy.DivideY(Ki).NormalizeY()
                                End If
                                deltaT = BrentExitStep(Ki, Vx, Vy, V, dFdT)
                                Exit Do
                            End If
                        End If
                    End If

                    If Double.IsNaN(fval) Then
                        IObj?.Close()
                        Return New Object() {-1}
                    End If

                    If ecount > 30 And Math.Sign(fval) <> Math.Sign(fval_ant) Then

                        'oscillating around the solution - use Brent with rigorous K-value evaluation

                        If xvals.Count >= 2 Then
                            Dim Tmin As Double = xvals.Min
                            Dim Tmax As Double = xvals.Max

                            If Tmin < Tmax Then
                                Dim bmin As New Brent
                                T = bmin.BrentOpt2(Tmin, Tmax, 500, etol, 100,
                                    Function(tval)
                                        Dim Kitmp = CalcK_NV(PP, Vx, Vy, tval, P, nonvolatile)
                                        If V = 0 Then
                                            Return Kitmp.MultiplyY(Vx).SumY - 1.0
                                        Else
                                            Return Vy.DivideY(Kitmp).SumY - 1.0
                                        End If
                                    End Function)
                            End If
                        End If

                        Ki = CalcK_NV(PP, Vx, Vy, T, P, nonvolatile)

                        If V = 0.0 Then
                            Vy = Ki.MultiplyY(Vx).NormalizeY()
                        Else
                            Vx = Vy.DivideY(Ki).NormalizeY()
                        End If

                        deltaT = BrentExitStep(Ki, Vx, Vy, V, dFdT)

                        Exit Do

                    Else

                        T = T + deltaT

                    End If

                    IObj2?.Paragraphs.Add(String.Format("Updated Temperature: {0} K", T))

                    WriteDebugInfo("PV Flash [NL]: Iteration #" & ecount & ", T = " & T & ", VF = " & V)

                    IObj2?.Close()

                    ' Clamp temperature to a reasonable minimum instead of aborting
                    If T < 50.0 Then
                        T = 50.0
                    End If

                Loop Until Double.IsNaN(T) = True Or ecount > maxit_e

            Else

                ecount = 0

                IObj?.SetCurrent

                Dim IObj2 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                Inspector.Host.CheckAndAdd(IObj2, "", "Flash_PV", "PV Flash Newton Iteration", "Pressure-Vapor Fraction Flash Algorithm Convergence Iteration Step")

                IObj2?.Paragraphs.Add(String.Format("This is the Newton convergence loop iteration #{0}. DWSIM will use the current values of T, y and x to calculate fugacity coefficients and update K using the Property Package rigorous models.", ecount))

                IObj2?.SetCurrent()

                IObj2?.Paragraphs.Add(String.Format("Tentative temperature value: {0} K", T))

                Do

                    IObj2?.SetCurrent

                    Dim IObj3 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                    Inspector.Host.CheckAndAdd(IObj3, "", "Flash_PV", "PV Flash Inner Iteration", "Pressure-Vapor Fraction Flash Algorithm Convergence Inner Iteration Step")

                    IObj3?.Paragraphs.Add(String.Format("This is the inner convergence loop iteration #{0}. DWSIM will use the current value of T to converge x and y.", ecount))

                    IObj3?.SetCurrent()

                    IObj3?.Paragraphs.Add(String.Format("Tentative value for K: {0}", Ki.ToMathArrayString))

                    Ki = CalcK_NV(PP, Vx, Vy, T, P, nonvolatile)

                    i = 0
                    Do
                        If Vz(i) <> 0 Then
                            Vy_ant(i) = Vy(i)
                            Vx_ant(i) = Vx(i)
                            Vy(i) = Vz(i) * Ki(i) / ((Ki(i) - 1) * V + 1)
                            Vx(i) = Vy(i) / Ki(i)
                        Else
                            Vy(i) = 0
                            Vx(i) = 0
                        End If
                        i += 1
                    Loop Until i = n + 1

                    Vx = Vx.NormalizeY()
                    Vy = Vy.NormalizeY()

                    IObj2?.Paragraphs.Add(String.Format("Updated x: {0}", Vx.ToMathArrayString))
                    IObj2?.Paragraphs.Add(String.Format("Updated y: {0}", Vy.ToMathArrayString))

                    If V <= 0.5 Then

                        stmp4 = Ki.MultiplyY(Vx).SumY

                    Else

                        stmp4 = Vy.DivideY(Ki).SumY

                    End If

                    If PP.ImplementsAnalyticalDerivatives Then
                        dKdT = PP.DW_CalcdKdT(Vx, Vy, T, P)
                    Else
                        If Settings.EnableParallelProcessing Then
                            If fpstencil Then
                                Dim task1 = TaskHelper.Run(Sub()
                                                               If PP.ShouldUseKvalueMethod2 Then
                                                                   K1 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T - 2 * epsilon, P, nonvolatile)
                                                               Else
                                                                   K1 = CalcK_NV(PP, Vx, Vy, T - 2 * epsilon, P, nonvolatile)
                                                               End If
                                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                                Dim task2 = TaskHelper.Run(Sub()
                                                               If PP.ShouldUseKvalueMethod2 Then
                                                                   K2 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T - epsilon, P, nonvolatile)
                                                               Else
                                                                   K2 = CalcK_NV(PP, Vx, Vy, T - epsilon, P, nonvolatile)
                                                               End If
                                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                                Dim task3 = TaskHelper.Run(Sub()
                                                               If PP.ShouldUseKvalueMethod2 Then
                                                                   K3 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T + epsilon, P, nonvolatile)
                                                               Else
                                                                   K3 = CalcK_NV(PP, Vx, Vy, T + epsilon, P, nonvolatile)
                                                               End If
                                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                                Dim task4 = TaskHelper.Run(Sub()
                                                               If PP.ShouldUseKvalueMethod2 Then
                                                                   K4 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T + 2 * epsilon, P, nonvolatile)
                                                               Else
                                                                   K4 = CalcK_NV(PP, Vx, Vy, T + 2 * epsilon, P, nonvolatile)
                                                               End If
                                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                                Task.WaitAll(task1, task2, task3, task4)
                                dKdT = K1.AddY(K2.MultiplyConstY(-8)).AddY(K3.MultiplyConstY(8).AddY(K4.MultiplyConstY(-1))).MultiplyConstY(1 / (12 * epsilon))
                            Else
                                Dim task1 = TaskHelper.Run(Sub()
                                                               If PP.ShouldUseKvalueMethod2 Then
                                                                   K1 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T - epsilon, P, nonvolatile)
                                                               Else
                                                                   K1 = CalcK_NV(PP, Vx, Vy, T - epsilon, P, nonvolatile)
                                                               End If
                                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                                Dim task2 = TaskHelper.Run(Sub()
                                                               If PP.ShouldUseKvalueMethod2 Then
                                                                   K2 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T + epsilon, P, nonvolatile)
                                                               Else
                                                                   K2 = CalcK_NV(PP, Vx, Vy, T + epsilon, P, nonvolatile)
                                                               End If
                                                           End Sub, Settings.TaskCancellationTokenSource.Token)
                                Task.WaitAll(task1, task2)
                                dKdT = K2.SubtractY(K1).MultiplyConstY(1 / (2 * epsilon))
                            End If
                        Else
                            IObj?.SetCurrent
                            If PP.ShouldUseKvalueMethod2 Then
                                K1 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T - epsilon, P, nonvolatile)
                            Else
                                K1 = CalcK_NV(PP, Vx, Vy, T - epsilon, P, nonvolatile)
                            End If
                            IObj?.SetCurrent
                            If PP.ShouldUseKvalueMethod2 Then
                                K2 = CalcK_NV(PP, Vx.MultiplyConstY(L).AddY(Vy.MultiplyConstY(V)), T + epsilon, P, nonvolatile)
                            Else
                                K2 = CalcK_NV(PP, Vx, Vy, T + epsilon, P, nonvolatile)
                            End If
                            dKdT = K2.SubtractY(K1).MultiplyConstY(1 / (2 * epsilon))
                        End If
                    End If

                    If V <= 0.5 Then

                        dFdT = Vx.MultiplyY(dKdT).SumY

                        IObj2?.Paragraphs.Add(String.Format("dK/dT: {0}", dKdT.ToMathArrayString))

                    Else

                        dFdT = -Vy.DivideY(Ki).DivideY(Ki).MultiplyY(dKdT).SumY

                        IObj2?.Paragraphs.Add(String.Format("dK/dT: {0}", dKdT.ToMathArrayString))

                    End If

                    ecount += 1

                    fval_ant = fval
                    fval = stmp4 - 1

                    xvals.Add(T)
                    fvals.Add(fval)

                    Tant = T

                    ' Adaptive damping: reduce when oscillation detected
                    Dim currentDf As Double = df
                    If ecount > 1 AndAlso Math.Sign(fval) <> Math.Sign(fval_ant) Then
                        currentDf = df * 0.5
                    End If

                    deltaT = -currentDf * fval / dFdT

                    IObj2?.Paragraphs.Add(String.Format("Temperature error: {0} K", deltaT))

                    If Abs(deltaT) < etol / 1000 And ecount > 5 Then Exit Do

                    ' Progressive deltaT limiting
                    Dim currentMaxdT As Double = maxdT / (1.0 + Math.Floor(ecount / 10.0))
                    If Abs(deltaT) > currentMaxdT Then
                        T = T + Sign(deltaT) * currentMaxdT
                    Else
                        T = T + deltaT
                    End If

                    IObj2?.Paragraphs.Add(String.Format("Updated Temperature: {0} K", T))

                    e1 = Vx.SubtractY(Vx_ant).AbsSumY + Vy.SubtractY(Vy_ant).AbsSumY

                    WriteDebugInfo("PV Flash [NL]: Iteration #" & ecount & ", T = " & T & ", VF = " & V)

                    If Not PP.CurrentMaterialStream.Flowsheet Is Nothing Then PP.CurrentMaterialStream.Flowsheet.CheckStatus()

                    IObj2?.Close()

                    ' Clamp temperature to a reasonable minimum
                    If T < 50.0 Then
                        T = 50.0
                    End If

                    ' Oscillation fallback: use Brent with rigorous evaluation
                    If ecount > 30 And Math.Sign(fval) <> Math.Sign(fval_ant) And xvals.Count >= 2 Then
                        Dim Tmin As Double = xvals.Min
                        Dim Tmax As Double = xvals.Max
                        If Tmin < Tmax Then
                            Dim bmin As New Brent
                            T = bmin.BrentOpt2(Tmin, Tmax, 500, etol, 100,
                                Function(tval)
                                    Dim Kitmp = CalcK_NV(PP, Vx, Vy, tval, P, nonvolatile)
                                    If V <= 0.5 Then
                                        Return Kitmp.MultiplyY(Vx).SumY - 1.0
                                    Else
                                        Return Vy.DivideY(Kitmp).SumY - 1.0
                                    End If
                                End Function)
                            Ki = CalcK_NV(PP, Vx, Vy, T, P, nonvolatile)
                            i = 0
                            Do
                                If Vz(i) <> 0 Then
                                    Vy(i) = Vz(i) * Ki(i) / ((Ki(i) - 1) * V + 1)
                                    Vx(i) = Vy(i) / Ki(i)
                                End If
                                i += 1
                            Loop Until i = n + 1
                            Vx = Vx.NormalizeY()
                            Vy = Vy.NormalizeY()
                            Exit Do
                        End If
                    End If

                Loop Until (Math.Abs(fval) < etol And e1 < etol) Or Double.IsNaN(T) = True Or ecount > maxit_e

            End If

            d2 = Date.Now

            dt = d2 - d1

            If ecount > maxit_e Then
                IObj?.Close()
                Return New Object() {-1}
            End If

            ' Never hand back an unconverged temperature dressed as a solution: a NaN here would
            ' otherwise flow into the property calculation and surface far away as an unrelated
            ' "unable to calculate the compressibility factor" error. Report failure instead so the
            ' caller can extrapolate or fall back.
            If Double.IsNaN(T) OrElse Double.IsInfinity(T) OrElse T <= 0.0 Then
                IObj?.Close()
                Return New Object() {-1}
            End If

            'an activity-coefficient package has no trivial solution: K within 0.01 of 1 is a real azeotrope
            If PP.PackageType <> PropertyPackages.PackageType.ActivityCoefficient AndAlso PP.AUX_CheckTrivial(Ki, 0.01, Vz) Then
                IObj?.Close()
                Return New Object() {-1}
            End If

            WriteDebugInfo("PV Flash [NL]: Converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")

            IObj?.Paragraphs.Add("The algorithm converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")

            IObj?.Paragraphs.Add(String.Format("Final converged value for T: {0}", T))

            IObj?.Close()

            If S > 0 Then

                ' Back to the original basis: the vapour and the liquid the equilibrium returned
                ' are fractions of the solid-free part, which is (1 - S) of the whole.
                Dim VnL = Vx.MultiplyConstY(L * SolidFreeBasis)
                Dim VnV = Vy.MultiplyConstY(V * SolidFreeBasis)
                Dim VnS = Vs.MultiplyConstY(S)

                V = V * SolidFreeBasis
                L = VnL.AddY(VnS).SumY

                Vx = VnL.AddY(VnS).MultiplyConstY(1 / (L + 0.0000000001))

                For i = 0 To n
                    If Vs(i) > 0.0 Then Ki(i) = 1.0E-20 / Vx(i)
                Next

            End If

            Return New Object() {L, V, Vx, Vy, T, ecount, Ki, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector, deltaT}

        End Function

        Public Function Flash_PV_Saturated_Newton(ByVal Vz As Double(), ByVal P As Double, ByVal V As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PV", Name & " (PV Flash)", "Pressure/Vapor Fraction Flash Algorithm Routine", True)

            IObj?.Paragraphs.Add("This routine calculates the temperature at which the specified mixture composition finds itself in vapor-liquid equilibrium with a vapor phase mole fraction equal to V at the specified P.")

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))

            IObj?.Paragraphs.Add(String.Format("Pressure: {0} Pa", P))
            IObj?.Paragraphs.Add(String.Format("Vapor Mole Fraction: {0} ", V))
            IObj?.Paragraphs.Add(String.Format("Compounds: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz.ToMathArrayString))

            Dim i, n, ecount As Integer
            Dim d1, d2 As Date, dt As TimeSpan
            Dim L, Lf, Vf, T, deltaT, deltaT_ant, epsilon, df, maxdT As Double
            Dim e1 As Double

            d1 = Date.Now

            etol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_External_Loop_Tolerance).ToDoubleFromInvariant
            maxit_e = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_External_Iterations)
            itol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Internal_Loop_Tolerance).ToDoubleFromInvariant
            maxit_i = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_Internal_Iterations)

            epsilon = Me.FlashSettings(Interfaces.Enums.FlashSetting.PVFlash_TemperatureDerivativeEpsilon).ToDoubleFromInvariant
            df = Me.FlashSettings(Interfaces.Enums.FlashSetting.PVFlash_FixedDampingFactor).ToDoubleFromInvariant
            maxdT = Me.FlashSettings(Interfaces.Enums.FlashSetting.PVFlash_MaximumTemperatureChange).ToDoubleFromInvariant

            n = Vz.Length - 1

            PP = PP
            Vf = V
            L = 1 - V
            Lf = 1 - Vf

            Dim Vx(n), Vy(n), Vx_ant(n), Vy_ant(n), Vp(n), Ki(n) As Double
            Dim Vt(n), VTc(n), dFdT, Tsat(n) As Double

            VTc = PP.RET_VTC()

            If Tref = 0.0# Then
                i = 0
                Tref = 0.0#
                Do
                    Tref += Vz(i) * PP.AUX_TSATi(P, i)
                    i += 1
                Loop Until i = n + 1
            End If

            T = Tref

            'Calculate Ki`s

            If Not ReuseKI Then
                i = 0
                Do
                    IObj?.SetCurrent
                    Vp(i) = PP.AUX_PVAPi(i, T)
                    Ki(i) = Vp(i) / P
                    If Double.IsNaN(Ki(i)) Or Double.IsInfinity(Ki(i)) Then Ki(i) = 1.0E+20
                    i += 1
                Loop Until i = n + 1
            Else
                If Not PP.AUX_CheckTrivial(PrevKi, 0.01, Vz) And Not Double.IsNaN(PrevKi(0)) Then
                    For i = 0 To n
                        IObj?.SetCurrent
                        Ki(i) = PrevKi(i)
                        If Double.IsNaN(Ki(i)) Or Double.IsInfinity(Ki(i)) Then Ki(i) = 1.0E+20
                    Next
                Else
                    i = 0
                    Do
                        IObj?.SetCurrent
                        Vp(i) = PP.AUX_PVAPi(i, T)
                        Ki(i) = Vp(i) / P
                        If Double.IsNaN(Ki(i)) Or Double.IsInfinity(Ki(i)) Then Ki(i) = 1.0E+20
                        i += 1
                    Loop Until i = n + 1
                End If
            End If

            IObj?.Paragraphs.Add(String.Format("Initial estimates for T: {0} K", T))
            IObj?.Paragraphs.Add(String.Format("Initial estimates for K: {0}", Ki.ToMathArrayString))

            i = 0
            Do
                If Vz(i) <> 0 Then
                    Vy(i) = Vz(i) * Ki(i) / ((Ki(i) - 1) * V + 1)
                    If Double.IsInfinity(Vy(i)) Then Vy(i) = 0.0#
                    Vx(i) = Vy(i) / Ki(i)
                Else
                    Vy(i) = 0
                    Vx(i) = 0
                End If
                i += 1
            Loop Until i = n + 1

            Vx = Vx.NormalizeY()
            Vy = Vy.NormalizeY()

            IObj?.Paragraphs.Add(String.Format("Initial estimates for x: {0}", Vx.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Initial estimates for y: {0}", Vy.ToMathArrayString))

            If PP.AUX_IS_SINGLECOMP(Vz) Then
                WriteDebugInfo("PV Flash [NL]: Converged in 1 iteration.")
                T = 0
                For i = 0 To n
                    IObj?.SetCurrent
                    T += Vz(i) * PP.AUX_TSATi(P, i)
                Next
                IObj?.Close()
                If Vz.Count = 1 Then
                    Vx = New Double() {1.0}
                    Vy = New Double() {1.0}
                    Ki = New Double() {1.0}
                Else
                    ' temperature and K values from the model: see SingleCompoundSaturationT
                    T = NestedLoops.SingleCompoundSaturationT(PP, Vz, P, V, T, Ki, Vx, Vy, Nothing)
                End If
                Return New Object() {L, V, Vx, Vy, T, 0, Ki, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector}
            End If

            Dim xi0(n + 1), lbo(n + 1), ubo(n + 1), fi(n + 1), fugxi(n), fugzi(n), zi(n) As Double
            Dim jac As Double(,)

            If V > 0.0 And V < 1.0 Then

                Throw New Exception(L10n.T("This procedure is for calculation of saturation points only (V = 0 or V = 1)."))

            End If

            zi = Vz.Clone()
            For i = 0 To n
                If zi(i) = 0.0 Then zi(i) = 1.0E-20
            Next

            If V = 0 Then
                For i = 0 To n
                    xi0(i) = Vy(i)
                    If xi0(i) = 0.0 Then xi0(i) = 1.0E-20
                    xi0(i) = Log(xi0(i))
                    lbo(i) = Log(1.0E-20)
                    ubo(i) = Log(1.0)
                Next
            Else
                For i = 0 To n
                    xi0(i) = Vx(i)
                    If xi0(i) = 0.0 Then xi0(i) = 1.0E-20
                    xi0(i) = Log(xi0(i))
                    lbo(i) = Log(1.0E-20)
                    ubo(i) = Log(1.0)
                Next
            End If
            xi0(n + 1) = Log(T)
            lbo(n + 1) = Log(T * 0.2)
            ubo(n + 1) = Log(T * 3.0)

            Dim fmin = Function(xi() As Double)

                           If Double.IsNaN(xi.Sum) Then
                               For i = 0 To n
                                   fi(i) = Double.NaN
                               Next
                               Return fi
                           End If

                           T = Exp(xi.Last())

                           Dim xvar = xi.Take(n + 1).ToArray().ExpY()

                           If V = 0 Then
                               fugxi = PP.DW_CalcFugCoeff(xvar.NormalizeY(), T, P, State.Vapor)
                               fugzi = PP.DW_CalcFugCoeff(zi, T, P, State.Liquid)
                           Else
                               fugxi = PP.DW_CalcFugCoeff(xvar.NormalizeY(), T, P, State.Liquid)
                               fugzi = PP.DW_CalcFugCoeff(zi, T, P, State.Vapor)
                           End If
                           For i = 0 To n
                               fi(i) = Log(xvar(i)) + Log(fugxi(i)) - Log(zi(i)) - Log(fugzi(i))
                           Next
                           fi(n + 1) = Log(xvar.Sum())

                           Return fi.AbsSqrSumY()

                       End Function

            Dim ipopt As New Optimization.IPOPTSolver()
            ipopt.Tolerance = 0.0000000001

            Dim xf = ipopt.Solve(fmin, Nothing, xi0, lbo, ubo).ExpY()

            ecount = ipopt.Iterations

            If V = 0 Then
                Vy = xf.Take(n + 1).ToArray()
            Else
                Vx = xf.Take(n + 1).ToArray()
            End If
            T = xf.Last

            Ki = PP.DW_CalcKvalue(Vx, Vy, T, P)

            'jac = newton.Jacobian

            d2 = Date.Now

            dt = d2 - d1

            If ecount > maxit_e Then
                IObj?.Close()
                Return New Object() {-1}
            End If

            If PP.AUX_CheckTrivial(Ki, 0.01, Vz) Then
                IObj?.Close()
                Return New Object() {-1}
            End If

            WriteDebugInfo("PV Flash [NL]: Converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")

            IObj?.Paragraphs.Add("The algorithm converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")

            IObj?.Paragraphs.Add(String.Format("Final converged value for T: {0}", T))

            IObj?.Close()

            Return New Object() {L, V, Vx, Vy, T, ecount, Ki, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector, jac}

        End Function


        Public Function Flash_PV_Azeotrope_Temperature(ByVal Vz As Double(), ByVal P As Double, ByVal V As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Double

            Dim T, dx, validdx As New List(Of Double)
            Dim T0 As Double = Tref
            Dim xaz As Double = Vz(0)

            For i = 0 To 100 Step 5
                dx.Add(i / 100)
            Next

            CalculatingAzeotrope = True

            For Each item In dx
                If Math.Abs(xaz - item) > 0.05 Then
                    Try
                        T.Add(Flash_PV(New Double() {item, 1 - item}, P, V, T0, PP, ReuseKI, PrevKi)(4))
                        T0 = T.Last
                        validdx.Add(item)
                    Catch ex As Exception
                    End Try
                End If
            Next

            CalculatingAzeotrope = False

            Dim Taz = Interpolate.RationalWithPoles(validdx, T).Interpolate(xaz)

            Return Taz

        End Function

        Public Function Flash_PV_4(ByVal Vz As Double(), ByVal P As Double, ByVal V As Double, ByVal Tref As Double, ByVal PP As PropertyPackages.PropertyPackage, Optional ByVal ReuseKI As Boolean = False, Optional ByVal PrevKi As Double() = Nothing) As Object

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PV", Name & " (PV Flash)", "Pressure/Vapor Fraction Flash Algorithm Routine", True)

            IObj?.Paragraphs.Add("This routine calculates the temperature at which the specified mixture composition finds itself in vapor-liquid equilibrium with a vapor phase mole fraction equal to V at the specified P.")

            IObj?.Paragraphs.Add(String.Format("<h2>Input Parameters</h2>"))

            IObj?.Paragraphs.Add(String.Format("Pressure: {0} Pa", P))
            IObj?.Paragraphs.Add(String.Format("Vapor Mole Fraction: {0} ", V))
            IObj?.Paragraphs.Add(String.Format("Compounds: {0}", PP.RET_VNAMES.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Mole Fractions: {0}", Vz.ToMathArrayString))

            Dim i, n, ecount As Integer
            Dim d1, d2 As Date, dt As TimeSpan
            Dim L, Lf, Vf, T, epsilon, df, maxdT As Double

            d1 = Date.Now

            etol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_External_Loop_Tolerance).ToDoubleFromInvariant
            maxit_e = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_External_Iterations)
            itol = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Internal_Loop_Tolerance).ToDoubleFromInvariant
            maxit_i = Me.FlashSettings(Interfaces.Enums.FlashSetting.PTFlash_Maximum_Number_Of_Internal_Iterations)

            epsilon = Me.FlashSettings(Interfaces.Enums.FlashSetting.PVFlash_TemperatureDerivativeEpsilon).ToDoubleFromInvariant
            df = Me.FlashSettings(Interfaces.Enums.FlashSetting.PVFlash_FixedDampingFactor).ToDoubleFromInvariant
            maxdT = Me.FlashSettings(Interfaces.Enums.FlashSetting.PVFlash_MaximumTemperatureChange).ToDoubleFromInvariant

            n = Vz.Length - 1

            PP = PP
            Vf = V
            L = 1 - V
            Lf = 1 - Vf

            Dim Vx(n), Vy(n), Vx_ant(n), Vy_ant(n), Vp(n), Ki(n), fi(n), dVxy(n) As Double
            Dim Vt(n), VTc(n), Tsat(n) As Double

            VTc = PP.RET_VTC()
            fi = Vz.Clone

            i = 0
            Tref = 0.0#
            Do
                Tref += Vz(i) * PP.AUX_TSATi(P, i)
                i += 1
            Loop Until i = n + 1

            T = Tref

            'Calculate Ki`s

            If Not ReuseKI Then
                i = 0
                Do
                    IObj?.SetCurrent
                    Vp(i) = PP.AUX_PVAPi(i, T)
                    Ki(i) = Vp(i) / P
                    If Double.IsNaN(Ki(i)) Or Double.IsInfinity(Ki(i)) Then Ki(i) = 1.0E+20
                    i += 1
                Loop Until i = n + 1
            Else
                If Not PP.AUX_CheckTrivial(PrevKi, 0.01, Vz) And Not Double.IsNaN(PrevKi(0)) Then
                    For i = 0 To n
                        IObj?.SetCurrent
                        Ki(i) = PrevKi(i)
                        If Double.IsNaN(Ki(i)) Or Double.IsInfinity(Ki(i)) Then Ki(i) = 1.0E+20
                    Next
                Else
                    i = 0
                    Do
                        IObj?.SetCurrent
                        Vp(i) = PP.AUX_PVAPi(i, T)
                        Ki(i) = Vp(i) / P
                        If Double.IsNaN(Ki(i)) Or Double.IsInfinity(Ki(i)) Then Ki(i) = 1.0E+20
                        i += 1
                    Loop Until i = n + 1
                End If
            End If

            IObj?.Paragraphs.Add(String.Format("Initial estimates for T: {0} K", T))
            IObj?.Paragraphs.Add(String.Format("Initial estimates for K: {0}", Ki.ToMathArrayString))

            i = 0
            Do
                If Vz(i) <> 0 Then
                    Vy(i) = Vz(i) * Ki(i) / ((Ki(i) - 1) * V + 1)
                    If Double.IsInfinity(Vy(i)) Then Vy(i) = 0.0#
                    Vx(i) = Vy(i) / Ki(i)
                Else
                    Vy(i) = 0
                    Vx(i) = 0
                End If
                i += 1
            Loop Until i = n + 1

            Vx = Vx.NormalizeY()
            Vy = Vy.NormalizeY()

            IObj?.Paragraphs.Add(String.Format("Initial estimates for x: {0}", Vx.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Initial estimates for y: {0}", Vy.ToMathArrayString))

            If PP.AUX_IS_SINGLECOMP(Vz) Then
                WriteDebugInfo("PV Flash [NL]: Converged in 1 iteration.")
                T = 0
                For i = 0 To n
                    IObj?.SetCurrent
                    T += Vz(i) * PP.AUX_TSATi(P, i)
                Next
                IObj?.Close()
                If Vz.Count = 1 Then
                    Vx = New Double() {1.0}
                    Vy = New Double() {1.0}
                    Ki = New Double() {1.0}
                Else
                    ' temperature and K values from the model: see SingleCompoundSaturationT
                    T = NestedLoops.SingleCompoundSaturationT(PP, Vz, P, V, T, Ki, Vx, Vy, Nothing)
                End If
                Return New Object() {L, V, Vx, Vy, T, 0, Ki, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector}
            End If

            d2 = Date.Now

            dt = d2 - d1

            WriteDebugInfo("PV Flash [NL]: Converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")

            IObj?.Paragraphs.Add("The algorithm converged in " & ecount & " iterations. Time taken: " & dt.TotalMilliseconds & " ms.")

            IObj?.Paragraphs.Add(String.Format("Final converged value for T: {0}", T))

            IObj?.Close()

            Return New Object() {L, V, Vx, Vy, T, ecount, Ki, 0.0#, PP.RET_NullVector, 0.0#, PP.RET_NullVector}

        End Function


        Function OBJ_FUNC_PH_FLASH(ByVal Type As String, ByVal X As Double, ByVal P As Double, ByVal Vz() As Double, ByVal PP As PropertyPackages.PropertyPackage, ByVal ReuseKi As Boolean, ByVal Ki() As Double) As Object

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PH", "PH Flash Objective Function (Error)", "Pressure-Enthalpy Flash Algorithm Objective Function (Error) Calculation")

            IObj?.Paragraphs.Add("This routine calculates the current error between calculated and specified enthalpies.")

            IObj?.SetCurrent()

            Dim n As Integer = Vz.Length - 1
            Dim L1, L2, V, Vx1(), Vx2(), Vy(), Sx, Vs(), T As Double

            If Type = "PT" Then
                If PTFlashFunction IsNot Nothing Then
                    Dim tmp = PTFlashFunction.Invoke(Vz, P, X, PP, ReuseKi, Ki)
                    L1 = tmp(0)
                    V = tmp(1)
                    Vx1 = tmp(2)
                    Vy = tmp(3)
                    L2 = tmp(5)
                    Vx2 = tmp(6)
                    Sx = tmp(7)
                    Vs = tmp(8)
                    T = X
                Else
                    Dim tmp = Me.Flash_PT(Vz, P, X, PP, ReuseKi, Ki)
                    L1 = tmp(0)
                    V = tmp(1)
                    Vx1 = tmp(2)
                    Vy = tmp(3)
                    L2 = tmp(5)
                    Vx2 = tmp(6)
                    Sx = tmp(7)
                    Vs = tmp(8)
                    T = X
                End If
            Else
                Dim tmp As Object() = Me.Flash_PV(Vz, P, X, 0.0#, PP, ReuseKi, Ki)
                T = tmp(4)
                Dim hres = PerformHeuristicsTest(Vz, T, P, PP)
                Dim totalsolids = PP.EffectiveForcedSolids(Vz).Count
                Dim cprops = PP.DW_GetConstantProperties()
                For i = 0 To cprops.Count - 1
                    totalsolids += Convert.ToInt32(cprops(i).IsSolid)
                Next
                If hres.SolidPhase And Not totalsolids > 0 Then
                    tmp = New NestedLoopsSLE().Flash_PV(Vz, P, X, T, PP, False, Nothing)
                End If
                L1 = tmp(0)
                V = tmp(1)
                Vx1 = tmp(2)
                Vy = tmp(3)
                T = tmp(4)
                L2 = tmp(7)
                Vx2 = tmp(8)
                Sx = tmp(9)
                Vs = tmp(10)
            End If

            Dim _Hv, _Hl1, _Hl2, _Hs As Double

            _Hv = 0.0#
            _Hl1 = 0.0#
            _Hl2 = 0.0#
            _Hs = 0.0

            If Settings.EnableParallelProcessing Then
                Dim t1 = New Task(Sub()
                                      If V > 0 Then _Hv = PP.DW_CalcEnthalpy(Vy, T, P, State.Vapor)
                                  End Sub)
                Dim t2 = New Task(Sub()
                                      If L1 > 0 Then _Hl1 = PP.DW_CalcEnthalpy(Vx1, T, P, State.Liquid)
                                  End Sub)
                Dim t3 = New Task(Sub()
                                      If L2 > 0 Then _Hl2 = PP.DW_CalcEnthalpy(Vx2, T, P, State.Liquid)
                                  End Sub)
                Dim t4 = New Task(Sub()
                                      If Sx > 0 Then _Hs = PP.DW_CalcEnthalpy(Vs, T, P, State.Solid)
                                  End Sub)
                t1.Start()
                t2.Start()
                t3.Start()
                t4.Start()
                Task.WaitAll(t1, t2, t3, t4)
            Else
                If V > 0 Then _Hv = PP.DW_CalcEnthalpy(Vy, T, P, State.Vapor)
                If L1 > 0 Then _Hl1 = PP.DW_CalcEnthalpy(Vx1, T, P, State.Liquid)
                If L2 > 0 Then _Hl2 = PP.DW_CalcEnthalpy(Vx2, T, P, State.Liquid)
                If Sx > 0 Then _Hs = PP.DW_CalcEnthalpy(Vs, T, P, State.Solid)
            End If

            Dim mmg, mml, mml2, mms As Double
            mmg = PP.AUX_MMM(Vy)
            mml = PP.AUX_MMM(Vx1)
            mml2 = PP.AUX_MMM(Vx2)
            mms = PP.AUX_MMM(Vs)

            Dim herr = Hf - (mmg * V / (mmg * V + mml * L1 + mml2 * L2 + mms * Sx)) * _Hv -
                (mml * L1 / (mmg * V + mml * L1 + mml2 * L2 + mms * Sx)) * _Hl1 -
                (mml2 * L2 / (mmg * V + mml * L1 + mml2 * L2 + mms * Sx)) * _Hl2 -
                (mms * Sx / (mmg * V + mml * L1 + mml2 * L2 + mms * Sx)) * _Hs

            OBJ_FUNC_PH_FLASH = {herr, T, V, L1, Vy, Vx1}

            IObj?.Paragraphs.Add(String.Format("Specified Enthalpy: {0} kJ/kg", Hf))

            IObj?.Paragraphs.Add(String.Format("Current Error: {0} kJ/kg", herr))

            IObj?.Close()

            If Settings.DebugLevel > 0 Then WriteDebugInfo("PH Flash [NL]: Current T = " & T & ", Current H Error = " & herr)

            If Not PP.CurrentMaterialStream.Flowsheet Is Nothing Then PP.CurrentMaterialStream.Flowsheet.CheckStatus()

        End Function

        Function OBJ_FUNC_PS_FLASH(ByVal Type As String, ByVal X As Double, ByVal P As Double, ByVal Vz() As Double, ByVal PP As PropertyPackages.PropertyPackage, ByVal ReuseKi As Boolean, ByVal Ki() As Double) As Object

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Flash_PS", "PS Flash Objective Function (Error)", "Pressure-Entropy Flash Algorithm Objective Function (Error) Calculation")

            IObj?.Paragraphs.Add("This routine calculates the current error between calculated and specified entropies.")

            IObj?.SetCurrent()

            Dim n = Vz.Length - 1
            Dim L1, L2, V, Vx1(), Vx2(), Vy(), Sx, Vs(), T As Double

            If Type = "PT" Then
                If PTFlashFunction IsNot Nothing Then
                    Dim tmp = PTFlashFunction.Invoke(Vz, P, X, PP, ReuseKi, Ki)
                    L1 = tmp(0)
                    V = tmp(1)
                    Vx1 = tmp(2)
                    Vy = tmp(3)
                    L2 = tmp(5)
                    Vx2 = tmp(6)
                    Sx = tmp(7)
                    Vs = tmp(8)
                    T = X
                Else
                    Dim tmp = Me.Flash_PT(Vz, P, X, PP, ReuseKi, Ki)
                    L1 = tmp(0)
                    V = tmp(1)
                    Vx1 = tmp(2)
                    Vy = tmp(3)
                    L2 = tmp(5)
                    Vx2 = tmp(6)
                    Sx = tmp(7)
                    Vs = tmp(8)
                    T = X
                End If
            Else
                Dim tmp = Me.Flash_PV(Vz, P, X, 0.0#, PP, ReuseKi, Ki)
                T = tmp(4)
                Dim hres = PerformHeuristicsTest(Vz, T, P, PP)
                If hres.SolidPhase And Not PP.EffectiveForcedSolids(Vz).Count > 0 Then
                    tmp = New NestedLoopsSLE().Flash_PV(Vz, P, X, T, PP, ReuseKi, Ki)
                End If
                L1 = tmp(0)
                V = tmp(1)
                Vx1 = tmp(2)
                Vy = tmp(3)
                T = tmp(4)
                L2 = tmp(7)
                Vx2 = tmp(8)
                Sx = tmp(9)
                Vs = tmp(10)
            End If

            Dim _Sv, _Sl1, _Sl2, _Ss As Double

            _Sv = 0.0#
            _Sl1 = 0.0#
            _Sl2 = 0.0#
            _Ss = 0.0

            If V > 0 Then _Sv = PP.DW_CalcEntropy(Vy, T, P, State.Vapor)
            If L1 > 0 Then _Sl1 = PP.DW_CalcEntropy(Vx1, T, P, State.Liquid)
            If L2 > 0 Then _Sl2 = PP.DW_CalcEntropy(Vx2, T, P, State.Liquid)
            If Sx > 0 Then _Ss = PP.DW_CalcEntropy(Vs, T, P, State.Solid)

            Dim mmg, mml, mml2, mms As Double

            mmg = PP.AUX_MMM(Vy)
            mml = PP.AUX_MMM(Vx1)
            mml2 = PP.AUX_MMM(Vx2)
            mms = PP.AUX_MMM(Vs)

            Dim serr = Sf - (mmg * V / (mmg * V + mml * L1 + mml2 * L2 + mms * Sx)) * _Sv -
                (mml * L1 / (mmg * V + mml * L1 + mml2 * L2 + mms * Sx)) * _Sl1 -
                (mml2 * L2 / (mmg * V + mml * L1 + mml2 * L2 + mms * Sx)) * _Sl2 -
                (mms * Sx / (mmg * V + mml * L1 + mml2 * L2 + mms * Sx)) * _Ss

            OBJ_FUNC_PS_FLASH = {serr, T, V, L1, Vy, Vx1}

            IObj?.Paragraphs.Add(String.Format("Specified Entropy: {0} kJ/[kg.K]", Sf))

            IObj?.Paragraphs.Add(String.Format("Current Error: {0} kJ/[kg.K]", serr))

            IObj?.Close()

            WriteDebugInfo("PS Flash [NL]: Current T = " & T & ", Current S Error = " & serr)

            If Not PP.CurrentMaterialStream.Flowsheet Is Nothing Then PP.CurrentMaterialStream.Flowsheet.CheckStatus()

        End Function

        Function Herror(ByVal type As String, ByVal X As Double, ByVal P As Double, ByVal Vz() As Double, ByVal PP As PropertyPackages.PropertyPackage, ByVal ReuseKi As Boolean, ByVal Ki() As Double) As Object
            Return OBJ_FUNC_PH_FLASH(type, X, P, Vz, PP, ReuseKi, Ki)
        End Function

        Function Serror(ByVal type As String, ByVal X As Double, ByVal P As Double, ByVal Vz() As Double, ByVal PP As PropertyPackages.PropertyPackage, ByVal ReuseKi As Boolean, ByVal Ki() As Double) As Object
            Return OBJ_FUNC_PS_FLASH(type, X, P, Vz, PP, ReuseKi, Ki)
        End Function

    End Class

End Namespace
