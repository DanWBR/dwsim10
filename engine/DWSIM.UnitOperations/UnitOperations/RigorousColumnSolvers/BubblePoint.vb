'    Rigorous Columns (Distillation and Absorption) Solvers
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
Imports DWSIM.MathOps.MathEx.Optimization
Imports DWSIM.SharedClasses
Imports DWSIM.Thermodynamics
Imports DWSIM.Thermodynamics.PropertyPackages.Auxiliary.FlashAlgorithms
Imports DWSIM.UnitOperations.UnitOperations
Imports DWSIM.UnitOperations.UnitOperations.Auxiliary
Imports DWSIM.UnitOperations.UnitOperations.Auxiliary.SepOps
Imports DWSIM.UnitOperations.UnitOperations.Auxiliary.SepOps.SolvingMethods
Imports DWSIM.UnitOperations.UnitOperations.Column
Imports System.Math
Imports DWSIM.Localization

Namespace UnitOperations.Auxiliary.SepOps.SolvingMethods

    <System.Serializable()> Public Class WangHenkeMethod

        Inherits ColumnSolver

        'rate-based mode: the Murphree efficiency of every component on every stage (Nothing = the stage values)
        Private _effc()() As Double = Nothing

        Private _subcoolingdeltat As Double = 0.0

        Public Overrides ReadOnly Property Name As String
            Get
                Return "Wang-Henke Solver"
            End Get
        End Property

        Public Overrides ReadOnly Property Description As String
            Get
                Return "Wang-Henke Bubble-Point (BP) Solver"
            End Get
        End Property

        ' The temperature step in force for the current solve: the column's TemperatureStepFraction to
        ' start with, lowered by SolveWithFallbacks when the iteration does not converge.
        Private _trelax As Double = 0.5

        ''' <summary>
        ''' True when the solve only prepares the estimates of another solver. The specifications this method
        ''' cannot take directly are then left to that solver: the column is solved once, at the reflux ratio
        ''' and the bottoms rate of the estimates, and the search for the values that meet them is skipped.
        ''' Each point of that search is a full solve with its fallbacks, and on a column this method cannot
        ''' converge away from its start the search cost thousands of sweeps before the other solver began.
        ''' </summary>
        Public Property WarmUp As Boolean = False

        Public Function Solve(ByVal rc As Column, ByVal nc As Integer, ByVal ns As Integer, ByVal maxits As Integer,
                                ByVal tol As Double(), ByVal F As Double(), ByVal V As Double(),
                                ByVal Q As Double(), ByVal L As Double(),
                                ByVal VSS As Double(), ByVal LSS As Double(), ByVal Kval()() As Double,
                                ByVal x()() As Double, ByVal y()() As Double, ByVal z()() As Double,
                                ByVal fc()() As Double,
                                ByVal HF As Double(), ByVal T As Double(), ByVal P As Double(),
                                ByVal condt As DistillationColumn.condtype,
                                ByVal stopatitnumber As Integer,
                                ByVal eff() As Double,
                                ByVal coltype As Column.ColType,
                                ByVal pp As PropertyPackages.PropertyPackage,
                                ByVal specs As Dictionary(Of String, SepOps.ColumnSpec),
                                ByVal IdealK As Boolean, ByVal IdealH As Boolean,
                                Optional ByVal effc()() As Double = Nothing) As Object

            Dim tolerance = tol(0)
            _effc = effc

            Dim flashalgs As New List(Of FlashAlgorithm)

            For ia As Integer = 0 To ns
                Dim flashcopy = pp.FlashBase.GetNewInstance()
                If flashcopy Is Nothing Then
                    flashalgs.Add(New NestedLoops With {.FlashSettings = pp.FlashBase.FlashSettings})
                Else
                    flashalgs.Add(flashcopy)
                End If
            Next

            Dim spval1, spval2 As Double
            Dim spci1, spci2 As Integer

            Select Case specs("C").SType
                Case ColumnSpec.SpecType.Component_Fraction,
                      ColumnSpec.SpecType.Stream_Ratio,
                      ColumnSpec.SpecType.Component_Recovery
                    spval1 = specs("C").SpecValue
                Case Else
                    spval1 = SystemsOfUnits.Converter.ConvertToSI(specs("C").SpecUnit, specs("C").SpecValue)
            End Select
            spci1 = specs("C").ComponentIndex
            Select Case specs("R").SType
                Case ColumnSpec.SpecType.Component_Fraction,
                      ColumnSpec.SpecType.Stream_Ratio,
                      ColumnSpec.SpecType.Component_Recovery
                    spval2 = specs("R").SpecValue
                Case Else
                    spval2 = SystemsOfUnits.Converter.ConvertToSI(specs("R").SpecUnit, specs("R").SpecValue)
            End Select
            spci2 = specs("R").ComponentIndex

            Dim specC_OK, specR_OK As Boolean

            Select Case specs("C").SType
                Case ColumnSpec.SpecType.Component_Fraction,
                ColumnSpec.SpecType.Component_Mass_Flow_Rate,
                ColumnSpec.SpecType.Component_Molar_Flow_Rate,
                ColumnSpec.SpecType.Component_Recovery,
                ColumnSpec.SpecType.Temperature
                    specC_OK = False
                Case Else
                    specC_OK = True
            End Select

            Select Case specs("R").SType
                Case ColumnSpec.SpecType.Component_Fraction,
                ColumnSpec.SpecType.Component_Mass_Flow_Rate,
                ColumnSpec.SpecType.Component_Molar_Flow_Rate,
                ColumnSpec.SpecType.Component_Recovery,
                ColumnSpec.SpecType.Temperature,
                ColumnSpec.SpecType.Stream_Ratio
                    specR_OK = False
                Case Else
                    specR_OK = True
            End Select

            If DirectCast(rc, DistillationColumn).ReboiledAbsorber Then specC_OK = True
            If DirectCast(rc, DistillationColumn).RefluxedAbsorber Then specR_OK = True

            Dim ObjFunctionValues As New List(Of Double)
            Dim ResultsVector As New List(Of Object)

            _trelax = 0.5
            If rc.TemperatureStepFraction > 0.0 AndAlso rc.TemperatureStepFraction <= 1.0 Then _trelax = rc.TemperatureStepFraction

            If Not specC_OK And Not specR_OK Then

                Dim refluxratio As Double = 0.0
                If specs("C").InitialEstimate.HasValue Then
                    refluxratio = specs("C").InitialEstimate.GetValueOrDefault()
                Else
                    If condt <> Column.condtype.Full_Reflux Then
                        refluxratio = (L(0) + LSS(0)) / LSS(0)
                    Else
                        refluxratio = (V(1) + F(0)) / V(0) - 1
                    End If
                End If

                Dim bottomsrate As Double = L.Last

                Dim newspecs As New Dictionary(Of String, ColumnSpec)
                Dim cspec As New ColumnSpec()
                cspec.SpecValue = refluxratio
                cspec.SType = ColumnSpec.SpecType.Stream_Ratio
                Dim rspec As New ColumnSpec()
                rspec.SpecValue = bottomsrate
                rspec.SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate
                newspecs.Add("C", cspec)
                newspecs.Add("R", rspec)

                Dim result As Object = Nothing

                If WarmUp Then
                    Return SolveWithFallbacks(rc, nc, ns, maxits, tolerance, F, V, Q, L, VSS, LSS, Kval,
                                              x, y, z, fc, HF, T, P, condt, stopatitnumber, eff,
                                              coltype, pp, newspecs, IdealK, IdealH, flashalgs)
                End If

                result = Solve_Internal(rc, nc, ns, maxits, tolerance, F, V, Q, L, VSS, LSS, Kval,
                                           x, y, z, fc, HF, T, P, condt, 50, eff,
                                           coltype, pp, newspecs, IdealK, IdealH, 0, flashalgs)

                T = result(0)
                V = result(1)
                L = result(2)
                VSS = result(3)
                LSS = result(4)
                y = result(5)
                x = result(6)
                Kval = result(7)
                Q = result(8)

                bottomsrate = L.Last

                Dim counter As Integer = 0

                Dim errfunc1 As Double = 1.0E+20
                Dim errfunc2 As Double = 1.0E+20

                Dim fbody As Func(Of Double(), Integer, Double, Integer, Double()) =
                    Function(xvars, mode, tol1, runs)

                        cspec.SpecValue = xvars(0)
                        rspec.SpecValue = xvars(1)

                        If cspec.SpecValue < 0 Then
                            cspec.SpecValue = -xvars(0)
                        End If

                        If rspec.SpecValue < 0 Then
                            rspec.SpecValue = -xvars(1)
                        End If

                        result = Solve_Internal(rc, nc, ns, maxits, tol1, F, V, Q, L, VSS, LSS, Kval,
                                x, y, z, fc, HF, T, P, condt, runs, eff,
                                coltype, pp, newspecs, IdealK, IdealH, mode, flashalgs)

                        'Return New Object() {Tj, Vj, Lj, VSSj, LSSj, yc, xc, K, Q, ic, t_error}

                        errfunc1 = 0.0
                        errfunc2 = 0.0

                        Dim T2 = result(0)
                        Dim V2 = result(1)
                        Dim L2 = result(2)
                        Dim VSS2 = result(3)
                        Dim LSS2 = result(4)
                        Dim y2 = result(5)
                        Dim x2 = result(6)
                        Dim Kval2 = result(7)
                        Dim Q2 = result(8)

                        Select Case specs("C").SType
                            Case ColumnSpec.SpecType.Component_Fraction
                                If condt <> Column.condtype.Full_Reflux Then
                                    If specs("C").SpecUnit = "M" Or specs("C").SpecUnit = "Molar" Then
                                        errfunc1 = Log(x2(0)(spci1) / spval1)
                                        specs("C").CalculatedValue = x2(0)(spci1)
                                    Else 'W
                                        errfunc1 = Log((pp.AUX_CONVERT_MOL_TO_MASS(x2(0))(spci1)) / spval1)
                                        specs("C").CalculatedValue = pp.AUX_CONVERT_MOL_TO_MASS(x2(0))(spci1)
                                    End If
                                Else
                                    If specs("C").SpecUnit = "M" Or specs("C").SpecUnit = "Molar" Then
                                        errfunc1 = Log((y2(0)(spci1)) / spval1)
                                        specs("C").CalculatedValue = y2(0)(spci1)
                                    Else 'W
                                        errfunc1 = Log((pp.AUX_CONVERT_MOL_TO_MASS(y2(0))(spci1)) / spval1)
                                        specs("C").CalculatedValue = pp.AUX_CONVERT_MOL_TO_MASS(y2(0))(spci1)
                                    End If
                                End If
                            Case ColumnSpec.SpecType.Component_Mass_Flow_Rate
                                If condt <> Column.condtype.Full_Reflux Then
                                    errfunc1 = Log((LSS2(0) * x2(0)(spci1) * pp.RET_VMM()(spci1) / 1000) / spval1)
                                    specs("C").CalculatedValue = LSS2(0) * x2(0)(spci1) * pp.RET_VMM()(spci1) / 1000
                                Else
                                    errfunc1 = Log((V2(0) * y2(0)(spci1) * pp.RET_VMM()(spci1) / 1000) / spval1)
                                    specs("C").CalculatedValue = V2(0) * y2(0)(spci1) * pp.RET_VMM()(spci1) / 1000
                                End If
                            Case ColumnSpec.SpecType.Component_Molar_Flow_Rate
                                If condt <> Column.condtype.Full_Reflux Then
                                    errfunc1 = Log((LSS2(0) * x2(0)(spci1)) / spval1)
                                    specs("C").CalculatedValue = LSS2(0) * x2(0)(spci1)
                                Else
                                    errfunc1 = Log((V2(0) * y2(0)(spci1)) / spval1)
                                    specs("C").CalculatedValue = V2(0) * y2(0)(spci1)
                                End If
                            Case ColumnSpec.SpecType.Component_Recovery
                                Dim rec As Double = spval1 / 100
                                Dim sumc As Double = 0
                                For j = 0 To ns
                                    sumc += z(j)(spci1) * F(j)
                                Next
                                If condt <> Column.condtype.Full_Reflux Then
                                    errfunc1 = Log(LSS2(0) * x2(0)(spci1) / sumc / rec)
                                    specs("C").CalculatedValue = LSS2(0) * x2(0)(spci1) / sumc * 100
                                Else
                                    errfunc1 = Log(V2(0) * y2(0)(spci1) / sumc / rec)
                                    specs("C").CalculatedValue = V2(0) * y2(0)(spci1) / sumc * 100
                                End If
                            Case ColumnSpec.SpecType.Temperature
                                errfunc1 = Log((T2(0)) / spval1)
                                specs("C").CalculatedValue = T2(0)
                        End Select

                        Select Case specs("R").SType
                            Case ColumnSpec.SpecType.Component_Fraction
                                If specs("R").SpecUnit = "M" Or specs("R").SpecUnit = "Molar" Then
                                    errfunc2 = Log((x2(ns)(spci2)) / spval2)
                                    specs("R").CalculatedValue = x2(ns)(spci2)
                                Else 'W
                                    errfunc2 = Log((pp.AUX_CONVERT_MOL_TO_MASS(x2(ns))(spci2)) / spval2)
                                    specs("R").CalculatedValue = pp.AUX_CONVERT_MOL_TO_MASS(x2(ns))(spci2)
                                End If
                            Case ColumnSpec.SpecType.Component_Mass_Flow_Rate
                                errfunc2 = Log((L2(ns) * x2(ns)(spci2) * pp.RET_VMM()(spci2) / 1000) / spval2)
                                specs("R").CalculatedValue = L2(ns) * x2(ns)(spci2) * pp.RET_VMM()(spci2) / 1000
                            Case ColumnSpec.SpecType.Component_Molar_Flow_Rate
                                errfunc2 = Log((L2(ns) * x2(ns)(spci2)) / spval2)
                                specs("R").CalculatedValue = L2(ns) * x2(ns)(spci2)
                            Case ColumnSpec.SpecType.Component_Recovery
                                Dim rec As Double = spval2 / 100
                                Dim sumc As Double = 0
                                For j = 0 To ns
                                    sumc += z(j)(spci2) * F(j)
                                Next
                                errfunc2 = Log(L2(ns) * x2(ns)(spci2) / sumc / rec)
                                specs("R").CalculatedValue = L2(ns) * x2(ns)(spci2) / sumc * 100
                            Case ColumnSpec.SpecType.Temperature
                                errfunc2 = Log(T2(ns) / spval2)
                                specs("R").CalculatedValue = T2(ns)
                            Case ColumnSpec.SpecType.Stream_Ratio
                                errfunc2 = Log(V2(ns) / L2(ns) / spval2)
                                specs("R").CalculatedValue = V2(ns) / L2(ns)
                        End Select

                        counter += 1

                        If Math.IEEERemainder(counter, 10) = 0.0 Then
                            pp.Flowsheet?.ShowMessage(String.Format(rc.GraphicObject.Tag + ": [BP Solver] external iteration #{0}, current objective function (error) value = {1}", counter, (errfunc1 + errfunc2) ^ 2), IFlowsheet.MessageType.Information)
                        End If

                        ResultsVector.Add(result)
                        ObjFunctionValues.Add(errfunc1 ^ 2 + errfunc2 ^ 2)

                        Return New Double() {errfunc1, errfunc2}

                    End Function

                If Double.IsNaN(errfunc1 + errfunc2) Then
                    Throw New Exception(pp.Flowsheet?.GetTranslatedString("DCGeneralError"))
                End If

                Dim bestset = MathNet.Numerics.RootFinding.Broyden.FindRoot(Function(xv0)
                                                                                Return fbody.Invoke(xv0, 0, tolerance, stopatitnumber)
                                                                            End Function,
                                                                       New Double() {refluxratio, bottomsrate}, tolerance, maxits)

                'Dim newton As New NewtonSolver
                'newton.Tolerance = tolerance
                'newton.MaxIterations = maxits
                'newton.Solve(Function(xv0)
                '                 Return fbody.Invoke(xv0, 0, tolerance, stopatitnumber)
                '             End Function, New Double() {refluxratio, bottomsrate})

                result = ResultsVector(ObjFunctionValues.IndexOf(ObjFunctionValues.Min))

                pp.Flowsheet?.ShowMessage(String.Format(rc.GraphicObject.Tag + ": [BP Solver] converged at external iteration #{0}, final objective function (error) value = {1}", counter, (errfunc1 + errfunc2) ^ 2), IFlowsheet.MessageType.Information)

                Return result

            ElseIf Not specC_OK Then

                Dim refluxratio As Double = 0.0
                If specs("C").InitialEstimate.HasValue Then
                    refluxratio = specs("C").InitialEstimate.GetValueOrDefault()
                Else
                    If condt <> Column.condtype.Full_Reflux Then
                        refluxratio = (L(0) + LSS(0)) / LSS(0)
                    Else
                        refluxratio = (V(1) + F(0)) / V(0) - 1
                    End If
                End If

                Dim newspecs As New Dictionary(Of String, ColumnSpec)
                Dim cspec As New ColumnSpec()
                cspec.SpecValue = refluxratio
                cspec.SType = ColumnSpec.SpecType.Stream_Ratio

                newspecs.Add("C", cspec)
                newspecs.Add("R", specs("R"))

                Dim result As Object = Nothing

                result = SolveWithFallbacks(rc, nc, ns, maxits, tolerance, F, V, Q, L, VSS, LSS, Kval,
                                            x, y, z, fc, HF, T, P, condt, stopatitnumber, eff,
                                            coltype, pp, newspecs, IdealK, IdealH, flashalgs)

                If WarmUp Then Return result

                T = result(0)
                V = result(1)
                L = result(2)
                VSS = result(3)
                LSS = result(4)
                y = result(5)
                x = result(6)
                Kval = result(7)
                Q = result(8)

                Dim counter As Integer = 0

                Dim errfunc As Double = 1.0E+20

                MathNet.Numerics.RootFinding.Broyden.FindRoot(
                    Function(xvars)

                        cspec.SpecValue = xvars(0)

                        If cspec.SpecValue < 0 Then cspec.SpecValue = -cspec.SpecValue

                        result = SolveWithFallbacks(rc, nc, ns, maxits, tolerance, F, V, Q, L, VSS, LSS, Kval,
                                                    x, y, z, fc, HF, T, P, condt, stopatitnumber, eff,
                                                    coltype, pp, newspecs, IdealK, IdealH, flashalgs)

                        'Return New Object() {Tj, Vj, Lj, VSSj, LSSj, yc, xc, K, Q, ic, t_error}

                        errfunc = 0.0

                        Dim T2 = result(0)
                        Dim V2 = result(1)
                        Dim L2 = result(2)
                        Dim VSS2 = result(3)
                        Dim LSS2 = result(4)
                        Dim y2 = result(5)
                        Dim x2 = result(6)
                        Dim Kval2 = result(7)
                        Dim Q2 = result(8)

                        Select Case specs("C").SType
                            Case ColumnSpec.SpecType.Component_Fraction
                                If condt <> Column.condtype.Full_Reflux Then
                                    If specs("C").SpecUnit = "M" Or specs("C").SpecUnit = "Molar" Then
                                        errfunc = Log(x2(0)(spci1) / spval1)
                                        specs("C").CalculatedValue = x2(0)(spci1)
                                    Else 'W
                                        errfunc = Log((pp.AUX_CONVERT_MOL_TO_MASS(x2(0))(spci1)) / spval1)
                                        specs("C").CalculatedValue = pp.AUX_CONVERT_MOL_TO_MASS(x2(0))(spci1)
                                    End If
                                Else
                                    If specs("C").SpecUnit = "M" Or specs("C").SpecUnit = "Molar" Then
                                        errfunc = Log((y2(0)(spci1)) / spval1)
                                        specs("C").CalculatedValue = y2(0)(spci1)
                                    Else 'W
                                        errfunc = Log((pp.AUX_CONVERT_MOL_TO_MASS(y2(0))(spci1)) / spval1)
                                        specs("C").CalculatedValue = pp.AUX_CONVERT_MOL_TO_MASS(y2(0))(spci1)
                                    End If
                                End If
                            Case ColumnSpec.SpecType.Component_Mass_Flow_Rate
                                If condt <> Column.condtype.Full_Reflux Then
                                    errfunc = Log((LSS2(0) * x2(0)(spci1) * pp.RET_VMM()(spci1) / 1000) / spval1)
                                    specs("C").CalculatedValue = LSS2(0) * x2(0)(spci1) * pp.RET_VMM()(spci1) / 1000
                                Else
                                    errfunc = Log((V2(0) * y2(0)(spci1) * pp.RET_VMM()(spci1) / 1000) / spval1)
                                    specs("C").CalculatedValue = V2(0) * y2(0)(spci1) * pp.RET_VMM()(spci1) / 1000
                                End If
                            Case ColumnSpec.SpecType.Component_Molar_Flow_Rate
                                If condt <> Column.condtype.Full_Reflux Then
                                    errfunc = Log((LSS2(0) * x2(0)(spci1)) / spval1)
                                    specs("C").CalculatedValue = LSS2(0) * x2(0)(spci1)
                                Else
                                    errfunc = Log((V2(0) * y2(0)(spci1)) / spval1)
                                    specs("C").CalculatedValue = V2(0) * y2(0)(spci1)
                                End If
                            Case ColumnSpec.SpecType.Component_Recovery
                                Dim rec As Double = spval1 / 100
                                Dim sumc As Double = 0
                                For j = 0 To ns
                                    sumc += z(j)(spci1) * F(j)
                                Next
                                If condt <> Column.condtype.Full_Reflux Then
                                    errfunc = Log(LSS2(0) * x2(0)(spci1) / sumc / rec)
                                    specs("C").CalculatedValue = LSS2(0) * x2(0)(spci1) / sumc * 100
                                Else
                                    errfunc = Log(V2(0) * y2(0)(spci1) / sumc / rec)
                                    specs("C").CalculatedValue = V2(0) * y2(0)(spci1) / sumc * 100
                                End If
                            Case ColumnSpec.SpecType.Temperature
                                errfunc = Log((T2(0)) / spval1)
                                specs("C").CalculatedValue = T2(0)
                        End Select

                        Select Case specs("R").SType
                            Case ColumnSpec.SpecType.Component_Fraction
                                If specs("R").SpecUnit = "M" Or specs("R").SpecUnit = "Molar" Then
                                    specs("R").CalculatedValue = x2(ns)(spci2)
                                Else 'W
                                    specs("R").CalculatedValue = pp.AUX_CONVERT_MOL_TO_MASS(x2(ns))(spci2)
                                End If
                            Case ColumnSpec.SpecType.Component_Mass_Flow_Rate
                                specs("R").CalculatedValue = L2(ns) * x2(ns)(spci2) * pp.RET_VMM()(spci2) / 1000
                            Case ColumnSpec.SpecType.Component_Molar_Flow_Rate
                                specs("R").CalculatedValue = L2(ns) * x2(ns)(spci2)
                            Case ColumnSpec.SpecType.Component_Recovery
                                Dim sumc As Double = 0
                                For j = 0 To ns
                                    sumc += z(j)(spci2) * F(j)
                                Next
                                specs("R").CalculatedValue = L2(ns) * x2(ns)(spci2) / sumc * 100
                            Case ColumnSpec.SpecType.Temperature
                                specs("R").CalculatedValue = T2(ns)
                            Case ColumnSpec.SpecType.Stream_Ratio
                                specs("R").CalculatedValue = V2(ns) / L2(ns)
                        End Select

                        counter += 1

                        If Math.IEEERemainder(counter, 10) = 0.0 Then
                            pp.Flowsheet?.ShowMessage(String.Format(rc.GraphicObject.Tag + ": [BP Solver] external iteration #{0}, current objective function (error) value = {1}", counter, errfunc), IFlowsheet.MessageType.Information)
                        End If

                        ResultsVector.Add(result)
                        ObjFunctionValues.Add(errfunc ^ 2)

                        Return New Double() {errfunc}

                    End Function, New Double() {refluxratio}, tolerance, maxits)

                If Double.IsNaN(errfunc) Or errfunc > tolerance Then Throw New Exception(pp.Flowsheet?.GetTranslatedString("DCGeneralError"))

                result = ResultsVector(ObjFunctionValues.IndexOf(ObjFunctionValues.Min))

                pp.Flowsheet?.ShowMessage(String.Format(rc.GraphicObject.Tag + ": [BP Solver] converged at external iteration #{0}, final objective function (error) value = {1}", counter, errfunc ^ 2), IFlowsheet.MessageType.Information)

                Return result

            ElseIf Not specR_OK Then

                ' The outer loop searches the bottoms rate. A bottoms rate at or above what the feeds
                ' leave after the side draws means no top product at all, where a boil-up ratio or a
                ' bottoms composition has no root and the inner solve can only fail, slowly; every rate
                ' the search tries is therefore kept strictly inside (0, bmax). Estimates that put the
                ' feed's liquid on every stage hand the search the whole feed as its start: begin
                ' from half of it instead.
                Dim bmax As Double = F.Sum
                For j = 1 To ns - 1
                    bmax -= LSS(j) + VSS(j)
                Next
                Dim blo As Double = 0.001 * bmax
                Dim bhi As Double = 0.999 * bmax

                Dim bottomsrate As Double = L.Last
                If Not (bottomsrate > blo AndAlso bottomsrate < bhi) Then bottomsrate = 0.5 * bmax

                Dim newspecs As New Dictionary(Of String, ColumnSpec)
                Dim rspec As New ColumnSpec()
                rspec.SpecValue = bottomsrate
                rspec.SType = ColumnSpec.SpecType.Product_Molar_Flow_Rate

                ' A condenser specification that fixes the distillate rate fixes the bottoms rate too,
                ' through the overall balance, and what is left free is the reflux. Searching the
                ' bottoms rate then moved the distillate away from its specification while the reflux
                ' stayed at whatever the estimates held, or drifted without bound inside one solve.
                ' In that case the bottoms rate is set from the balance and the search runs on the
                ' reflux ratio, in its logarithm.
                Dim searchReflux As Boolean = False
                Dim cspec As New ColumnSpec()
                cspec.SType = ColumnSpec.SpecType.Stream_Ratio
                Dim ulo As Double = Math.Log(0.001)
                Dim uhi As Double = Math.Log(1000.0)
                Dim u0 As Double = 0.0

                ' With a distillate rate in mass, the bottoms rate that closes the balance depends on the
                ' compositions of the other products, the side draws and the overhead vapour. Their mass
                ' is taken with the compositions at hand: those of the estimates before the first solve
                ' and, after each solve of the search, those it returned.
                Dim otherproducts As Boolean = False
                Dim feedmass As Double = 0.0
                Dim othermass As Func(Of Double()(), Double()(), Double(), Double(), Double(), Double) =
                    Function(xs, ys, lss1, vss1, v1)
                        Dim m As Double = 0.0
                        For j = 0 To ns
                            If j > 0 AndAlso lss1(j) > 0.0 Then m += lss1(j) * pp.AUX_MMM(xs(j)) / 1000.0
                            If vss1(j) > 0.0 Then m += vss1(j) * pp.AUX_MMM(ys(j)) / 1000.0
                        Next
                        If condt = Column.condtype.Partial_Condenser AndAlso v1(0) > 0.0 Then m += v1(0) * pp.AUX_MMM(ys(0)) / 1000.0
                        Return m
                    End Function

                If Not DirectCast(rc, DistillationColumn).ReboiledAbsorber Then
                    Dim draws As Double = 0.0
                    For j = 0 To ns
                        If j > 0 Then draws += LSS(j)
                        draws += VSS(j)
                    Next
                    ' the vapour leaving the condenser is a product of its own only with a partial condenser:
                    ' the estimates of a total condenser carry a floor of 1E-10 there
                    Dim overheadvapor As Double = If(condt = Column.condtype.Partial_Condenser, V(0), 0.0)
                    Select Case specs("C").SType
                        Case ColumnSpec.SpecType.Product_Molar_Flow_Rate
                            rspec.SpecValue = F.Sum - draws - overheadvapor - spval1
                            searchReflux = True
                        Case ColumnSpec.SpecType.Product_Mass_Flow_Rate
                            For j = 0 To ns
                                If F(j) > 0.0 Then feedmass += F(j) * pp.AUX_MMM(z(j)) / 1000.0
                            Next
                            otherproducts = draws > 0.0 OrElse overheadvapor > 0.0
                            rspec.SType = ColumnSpec.SpecType.Product_Mass_Flow_Rate
                            rspec.SpecValue = feedmass - spval1
                            If otherproducts Then rspec.SpecValue -= othermass(x, y, LSS, VSS, V)
                            searchReflux = True
                    End Select
                End If

                If searchReflux Then
                    If rspec.SpecValue <= 0.0 Then Throw New Exception(L10n.T("the distillate rate specified is not below what the feeds supply after the side draws"))
                    Dim rr0 As Double
                    If specs("C").InitialEstimate.HasValue Then
                        rr0 = specs("C").InitialEstimate.GetValueOrDefault()
                    ElseIf condt <> Column.condtype.Full_Reflux Then
                        rr0 = L(0) / LSS(0)
                    Else
                        rr0 = (V(1) + F(0)) / V(0) - 1
                    End If
                    If Double.IsNaN(rr0) OrElse Double.IsInfinity(rr0) Then rr0 = 1.0
                    rr0 = Math.Min(Math.Max(rr0, 0.05), 50.0)
                    u0 = Math.Log(rr0)
                    cspec.SpecValue = rr0
                    newspecs.Add("C", cspec)
                Else
                    newspecs.Add("C", specs("C"))
                End If
                newspecs.Add("R", rspec)

                Dim result As Object = Nothing

                result = SolveWithFallbacks(rc, nc, ns, maxits, tolerance, F, V, Q, L, VSS, LSS, Kval,
                                            x, y, z, fc, HF, T, P, condt, stopatitnumber, eff,
                                            coltype, pp, newspecs, IdealK, IdealH, flashalgs)

                If WarmUp Then Return result

                T = result(0)
                V = result(1)
                L = result(2)
                VSS = result(3)
                LSS = result(4)
                y = result(5)
                x = result(6)
                Kval = result(7)
                Q = result(8)

                bottomsrate = Math.Min(Math.Max(L.Last, blo), bhi)

                Dim counter As Integer = 0
                Dim errfunc As Double = 1.0E+20

                Dim freb As Func(Of Double, Integer, Double) =
                Function(xvar, mode)

                    If searchReflux Then
                        cspec.SpecValue = Math.Exp(Math.Min(Math.Max(xvar, ulo), uhi))
                    Else
                        rspec.SpecValue = Math.Min(Math.Max(xvar, blo), bhi)
                    End If

                    ' with the same temperature-step fallbacks as the column's own first solve (and as
                    ' the condenser's outer loop above): a column that needs a smaller step needs it at
                    ' every bottoms rate the search tries, not only at the first
                    result = SolveWithFallbacks(rc, nc, ns, maxits, tolerance, F, V, Q, L, VSS, LSS, Kval,
                                                x, y, z, fc, HF, T, P, condt, stopatitnumber, eff,
                                                coltype, pp, newspecs, IdealK, IdealH, flashalgs)

                    errfunc = 0.0

                    Dim T2 = result(0)
                    Dim V2 = result(1)
                    Dim L2 = result(2)
                    Dim VSS2 = result(3)
                    Dim LSS2 = result(4)
                    Dim y2 = result(5)
                    Dim x2 = result(6)
                    Dim Kval2 = result(7)
                    Dim Q2 = result(8)

                    If mode = 1 Then
                        T = result(0)
                        V = result(1)
                        L = result(2)
                        VSS = result(3)
                        LSS = result(4)
                        y = result(5)
                        x = result(6)
                        Kval = result(7)
                        Q = result(8)
                    End If

                    ' bottoms rate of the next solve, with the other products as this one left them
                    If searchReflux AndAlso otherproducts Then
                        Dim bm As Double = feedmass - spval1 - othermass(DirectCast(result(6), Double()()), DirectCast(result(5), Double()()),
                                                                         DirectCast(result(4), Double()), DirectCast(result(3), Double()),
                                                                         DirectCast(result(1), Double()))
                        If bm > 0.0 Then rspec.SpecValue = bm
                    End If

                    Select Case specs("C").SType
                        Case ColumnSpec.SpecType.Component_Fraction
                            If condt <> Column.condtype.Full_Reflux Then
                                If specs("C").SpecUnit = "M" Or specs("C").SpecUnit = "Molar" Then
                                    specs("C").CalculatedValue = x2(0)(spci1)
                                Else 'W
                                    specs("C").CalculatedValue = pp.AUX_CONVERT_MOL_TO_MASS(x2(0))(spci1)
                                End If
                            Else
                                If specs("C").SpecUnit = "M" Or specs("C").SpecUnit = "Molar" Then
                                    specs("C").CalculatedValue = y2(0)(spci1)
                                Else 'W
                                    specs("C").CalculatedValue = pp.AUX_CONVERT_MOL_TO_MASS(y2(0))(spci1)
                                End If
                            End If
                        Case ColumnSpec.SpecType.Component_Mass_Flow_Rate
                            If condt <> Column.condtype.Full_Reflux Then
                                specs("C").CalculatedValue = LSS2(0) * x2(0)(spci1) * pp.RET_VMM()(spci1) / 1000
                            Else
                                specs("C").CalculatedValue = V2(0) * y2(0)(spci1) * pp.RET_VMM()(spci1) / 1000
                            End If
                        Case ColumnSpec.SpecType.Component_Molar_Flow_Rate
                            If condt <> Column.condtype.Full_Reflux Then
                                specs("C").CalculatedValue = LSS2(0) * x2(0)(spci1)
                            Else
                                specs("C").CalculatedValue = V2(0) * y2(0)(spci1)
                            End If
                        Case ColumnSpec.SpecType.Component_Recovery
                            Dim sumc As Double = 0
                            For j = 0 To ns
                                sumc += z(j)(spci1) * F(j)
                            Next
                            If condt <> Column.condtype.Full_Reflux Then
                                specs("C").CalculatedValue = LSS2(0) * x2(0)(spci1) / sumc * 100
                            Else
                                specs("C").CalculatedValue = V2(0) * y2(0)(spci1) / sumc * 100
                            End If
                        Case ColumnSpec.SpecType.Temperature
                            specs("C").CalculatedValue = T2(0)
                    End Select

                    Select Case specs("R").SType
                        Case ColumnSpec.SpecType.Component_Fraction
                            If specs("R").SpecUnit = "M" Or specs("R").SpecUnit = "Molar" Then
                                errfunc = Log((x2(ns)(spci2)) / spval2)
                                specs("R").CalculatedValue = x2(ns)(spci2)
                            Else 'W
                                errfunc = Log((pp.AUX_CONVERT_MOL_TO_MASS(x2(ns))(spci2)) / spval2)
                                specs("R").CalculatedValue = pp.AUX_CONVERT_MOL_TO_MASS(x2(ns))(spci2)
                            End If
                        Case ColumnSpec.SpecType.Component_Mass_Flow_Rate
                            errfunc = Log((L2(ns) * x2(ns)(spci2) * pp.RET_VMM()(spci2) / 1000) / spval2)
                            specs("R").CalculatedValue = L2(ns) * x2(ns)(spci2) * pp.RET_VMM()(spci2) / 1000
                        Case ColumnSpec.SpecType.Component_Molar_Flow_Rate
                            errfunc = Log((L2(ns) * x2(ns)(spci2)) / spval2)
                            specs("R").CalculatedValue = L2(ns) * x2(ns)(spci2)
                        Case ColumnSpec.SpecType.Component_Recovery
                            Dim rec As Double = spval2 / 100
                            Dim sumc As Double = 0
                            For j = 0 To ns
                                sumc += z(j)(spci2) * F(j)
                            Next
                            errfunc = Log(L2(ns) * x2(ns)(spci2) / sumc / rec)
                            specs("R").CalculatedValue = L2(ns) * x2(ns)(spci2) / sumc * 100
                        Case ColumnSpec.SpecType.Temperature
                            errfunc = Log(T2(ns) / spval2)
                            specs("R").CalculatedValue = T2(ns)
                        Case ColumnSpec.SpecType.Stream_Ratio
                            errfunc = Log(V2(ns) / L2(ns) / spval2)
                            specs("R").CalculatedValue = V2(ns) / L2(ns)
                    End Select

                    counter += 1

                    If Math.IEEERemainder(counter, 10) = 0.0 Then
                        pp.Flowsheet?.ShowMessage(String.Format(rc.GraphicObject.Tag + ": [BP Solver] external iteration #{0}, current objective function (error) value = {1}", counter, errfunc), IFlowsheet.MessageType.Information)
                    End If

                    ResultsVector.Add(result)
                    ObjFunctionValues.Add(errfunc ^ 2)

                    Return errfunc

                End Function

                counter = 0
                errfunc = 1.0E+20

                ObjFunctionValues.Clear()
                ResultsVector.Clear()

                If searchReflux Then
                    SearchBottomsRate(Function(xvar)
                                          Return freb.Invoke(xvar, 1)
                                      End Function, u0, ulo, uhi, tolerance, maxits)
                Else
                    SearchBottomsRate(Function(xvar)
                                          Return freb.Invoke(xvar, 1)
                                      End Function, bottomsrate, blo, bhi, tolerance, maxits)
                End If

                If Double.IsNaN(errfunc) Or Math.Abs(errfunc) > tolerance Then Throw New Exception(pp.Flowsheet?.GetTranslatedString("DCGeneralError"))

                result = ResultsVector(ObjFunctionValues.IndexOf(ObjFunctionValues.Min))

                pp.Flowsheet?.ShowMessage(String.Format(rc.GraphicObject.Tag + ": [BP Solver] converged at external iteration #{0}, final objective function (error) value = {1}", counter, errfunc ^ 2), IFlowsheet.MessageType.Information)

                Return result

            Else

                Return SolveWithFallbacks(rc, nc, ns, maxits, tolerance, F, V, Q, L, VSS, LSS, Kval, x, y, z, fc, HF, T, P, condt,
                                          stopatitnumber, eff, coltype, pp, specs, IdealK, IdealH, flashalgs)

            End If

        End Function

        ''' <summary>
        ''' The root of a reboiler specification's residual f in the bottoms rate, inside (blo, bhi).
        ''' Every evaluation is a full column solve, warm-started from the last one, and the solves
        ''' that cost most are those near the ends of the interval, where the top product or the
        ''' bottoms vanishes and the inner solve either cannot converge or fails slowly. So the ends
        ''' are never evaluated: from the start the search walks towards the root by secant steps,
        ''' each held to half the remaining distance to the end it is heading for, until the residual
        ''' changes sign, and then closes the bracket by regula falsi (Illinois). An inner solve that
        ''' fails marks the point as beyond reach: that end of the interval is moved to it and the
        ''' search retries half way back. Throws when the residual has no root in reach.
        ''' </summary>
        Private Shared Function SearchBottomsRate(f As Func(Of Double, Double), b0 As Double,
                                                  blo As Double, bhi As Double,
                                                  tol As Double, maxits As Integer) As Double

            Dim lo As Double = blo, hi As Double = bhi
            Dim evals As Integer = 0, fails As Integer = 0

            Dim fsafe As Func(Of Double, Double) = Function(b)
                                                       evals += 1
                                                       Try
                                                           Return f(b)
                                                       Catch ex As Exception
                                                           fails += 1
                                                           Return Double.NaN
                                                       End Try
                                                   End Function

            Dim xa As Double = b0
            Dim fa As Double = fsafe(xa)
            If Double.IsNaN(fa) Then Throw New Exception(L10n.T("the column did not converge at the starting bottoms rate"))
            If Math.Abs(fa) <= tol Then Return xa

            ' a second point a tenth of the way to the upper end (or the lower, if that one fails)
            Dim xb As Double = xa + 0.1 * (hi - xa)
            Dim fb As Double = fsafe(xb)
            If Double.IsNaN(fb) Then
                hi = xb
                xb = xa - 0.1 * (xa - lo)
                fb = fsafe(xb)
                If Double.IsNaN(fb) Then Throw New Exception(L10n.T("the column did not converge either side of the starting bottoms rate"))
            End If

            ' walk until the residual changes sign; xb is always the better of the two points
            Do While Math.Sign(fa) = Math.Sign(fb)
                If Math.Abs(fb) <= tol Then Return xb
                If Math.Abs(fb) > Math.Abs(fa) Then
                    Dim xt = xa, ft = fa
                    xa = xb : fa = fb
                    xb = xt : fb = ft
                End If
                If evals > maxits OrElse fails > 8 Then Throw New Exception(L10n.T("couldn't find a bottoms rate in reach that meets the reboiler specification"))
                Dim dir As Integer = Math.Sign(xb - xa)
                Dim xend As Double = If(dir > 0, hi, lo)
                Dim xmax As Double = xb + 0.5 * (xend - xb)
                Dim xn As Double = xmax
                If fb <> fa Then
                    Dim xs As Double = xb - fb * (xb - xa) / (fb - fa)
                    If (xs - xb) * dir > 0 AndAlso (xs - xmax) * dir < 0 Then xn = xs
                End If
                If Math.Abs(xn - xb) < 0.000000001 * (bhi - blo) Then Throw New Exception(L10n.T("couldn't find a bottoms rate in reach that meets the reboiler specification"))
                Dim fn As Double = fsafe(xn)
                If Double.IsNaN(fn) Then
                    If dir > 0 Then hi = xn Else lo = xn
                Else
                    xa = xb : fa = fb
                    xb = xn : fb = fn
                End If
            Loop

            ' bracketed: regula falsi with the Illinois correction
            Dim side As Integer = 0
            Do
                If evals > maxits OrElse fails > 8 Then Throw New Exception(L10n.T("the bottoms rate search did not converge"))
                Dim xn As Double = xb - fb * (xb - xa) / (fb - fa)
                If Double.IsNaN(xn) OrElse Double.IsInfinity(xn) Then xn = 0.5 * (xa + xb)
                Dim fn As Double = fsafe(xn)
                If Double.IsNaN(fn) Then
                    xn = 0.5 * (xa + xb)
                    fn = fsafe(xn)
                    If Double.IsNaN(fn) Then Throw New Exception(L10n.T("the column did not converge inside the bracket on the bottoms rate"))
                End If
                If Math.Abs(fn) <= tol Then Return xn
                If Math.Sign(fn) = Math.Sign(fb) Then
                    fa *= If(side = -1, 0.5, 1.0)
                    side = -1
                Else
                    xa = xb : fa = fb
                    side = 1
                End If
                xb = xn : fb = fn
                If Math.Abs(xb - xa) < 0.000000000001 * (bhi - blo) Then Return xb
            Loop

        End Function

        ''' <summary>
        ''' One bubble-point solve with its fallbacks. The column's temperature step first, at the full
        ''' iteration budget, so a column that converges today is unaffected. When that does not converge,
        ''' the step is halved down to 0.1 (0.25, then 0.1) and the solve repeated from the same start, on
        ''' a reduced budget so a column that no step converges does not pay the full budget several times
        ''' over. When the fallbacks fail too, the wide-boiling path (Mode 1) as before. The step that
        ''' worked is kept for the rest of this solve, since the specification loops re-solve many times.
        ''' </summary>
        Private Function SolveWithFallbacks(rc As Column, nc As Integer, ns As Integer, maxits As Integer,
                                 tolerance As Double, F As Double(), V As Double(),
                                 Q As Double(), L As Double(),
                                 VSS As Double(), LSS As Double(), Kval()() As Double,
                                 x()() As Double, y()() As Double, z()() As Double,
                                 fc()() As Double,
                                 HF As Double(), T As Double(), P As Double(),
                                 condt As DistillationColumn.condtype,
                                 stopatitnumber As Integer,
                                 eff() As Double,
                                 coltype As Column.ColType,
                                 pp As PropertyPackages.PropertyPackage,
                                 specs As Dictionary(Of String, SepOps.ColumnSpec),
                                 IdealK As Boolean, IdealH As Boolean,
                                 flashalgs As List(Of FlashAlgorithm)) As Object

            ' First attempt at the column's own step (kept from a previous solve if it was lowered),
            ' at the full budget: a column that converges at its step is not slowed down.
            Try
                Return Solve_Internal(rc, nc, ns, maxits, tolerance, F, V, Q, L, VSS, LSS, Kval, x, y, z, fc, HF, T, P, condt, stopatitnumber, eff, coltype, pp, specs, IdealK, IdealH, 0, flashalgs)
            Catch ex As Exception
            End Try

            ' Exploratory rungs at a smaller step, on a reduced budget so a hard column does not pay the
            ' full budget on every rung. Enough to converge the columns these rungs are for.
            Dim fbmaxits As Integer = Math.Max(75, maxits \ 2)
            Do
                If _trelax <= 0.1 Then Exit Do
                _trelax = If(_trelax > 0.25, 0.25, 0.1)
                pp.Flowsheet?.ShowMessage(L10n.T("{0}: [BP Solver] did not converge, retrying with the temperature step relaxed to {1}", rc.GraphicObject.Tag, _trelax.ToString("0.00")), IFlowsheet.MessageType.Information)
                Try
                    Return Solve_Internal(rc, nc, ns, fbmaxits, tolerance, F, V, Q, L, VSS, LSS, Kval, x, y, z, fc, HF, T, P, condt, stopatitnumber, eff, coltype, pp, specs, IdealK, IdealH, 0, flashalgs)
                Catch ex As Exception
                End Try
            Loop

            ' Wide-boiling path as the last resort, at the full budget as before.
            Return Solve_Internal(rc, nc, ns, maxits, tolerance, F, V, Q, L, VSS, LSS, Kval, x, y, z, fc, HF, T, P, condt, stopatitnumber, eff, coltype, pp, specs, IdealK, IdealH, 1, flashalgs)

        End Function

        Public Function Solve_Internal(rc As Column, nc As Integer, ns As Integer, maxits As Integer,
                                 tolerance As Double, F As Double(), V As Double(),
                                 Q As Double(), L As Double(),
                                 VSS As Double(), LSS As Double(), Kval()() As Double,
                                 x()() As Double, y()() As Double, z()() As Double,
                                 fc()() As Double,
                                 HF As Double(), T As Double(), P As Double(),
                                 condt As DistillationColumn.condtype,
                                 stopatitnumber As Integer,
                                 eff() As Double,
                                 coltype As Column.ColType,
                                 pp As PropertyPackages.PropertyPackage,
                                 specs As Dictionary(Of String, SepOps.ColumnSpec),
                                 IdealK As Boolean, IdealH As Boolean, Mode As Integer,
                                 flashalgs As List(Of FlashAlgorithm)) As Object

            rc.ColumnSolverConvergenceReport = ""

            Dim reporter As Text.StringBuilder = Nothing

            If rc.CreateSolverConvergengeReport Then reporter = New Text.StringBuilder()

            pp.CurrentMaterialStream.Flowsheet.CheckStatus()

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Solve", "Bubble-Point (BP) Method", "Wang-Henke Bubble-Point (BP) Method for Distillation Columns", True)

            IObj?.SetCurrent()

            IObj?.Paragraphs.Add("Frequently, distillation involves species that cover a relatively narrow range of K-values. A particularly effective procedure for this case was suggested by Friday and Smith and developed in detail by Wang and Henke. It is referred to as the bubble-point (BP) method because a new set of stage temperatures is computed during each iteration from the bubble-point equations. All equations are partitioned and solved sequentially except for the M equations, which are solved separately for each component by the tridiagonal-matrix technique.")

            IObj?.Paragraphs.Add("Specifications are conditions and stage location of feeds, stage pressures, flow rates of sidestreams (note that liquid distillate flow rate, if any, is designated as U1), heat-transfer rates for all stages except stage 1 (condenser) and stage N (reboiler), total stages, bubble-point reflux flow rate, and vapor distillate flow rate.")

            IObj?.Paragraphs.Add("To initiate the calculations, values of tear variables, Vj and Tj, are assumed. Generally, it is sufficient to establish an initial set of Vj values based on constant-molar interstage flows using the specified reflux, distillate, feed, and sidestream flows. Initial Tj values can be provided by computing the bubble-point temperature of an estimated bottoms product and the dew-point temperature of an assumed distillate product (or computing a bubble-point temperature if distillate is liquid, or a temperature in between the dew point and bubble point if distillate is both vapor and liquid), and then using linear interpolation for the other stage temperatures.")

            IObj?.Paragraphs.Add("To solve the Tridiagonal Matrix for <mi>x_{i}</mi> by the Thomas method, <mi>K_{i,j}</mi> values are required. When they are composition-dependent, initial assumptions for all <mi>x_{i,j}</mi> and <mi>y_{i,j}</mi> values are also needed, unless ideal K-values are employed initially. For each iteration, the computed set of <mi>x_{i,j}</mi> values for each stage are not likely to satisfy the summation constraint. Although not mentioned by Wang and Henke, it is advisable to normalize the set of computed <mi>x_{i,j}</mi> values by the relation")

            IObj?.Paragraphs.Add("<m>(x_{i,j})_{normalized}=\frac{x_{i,j}}{\sum\limits_{i=1}^{C}{x_{i,j}} }</m>")

            IObj?.Paragraphs.Add("New temperatures for the stages are obtained by bubble point calculations using normalized <mi>x_{i,j}</mi> values.")

            IObj?.Paragraphs.Add("Values of <mi>y_{i,j}</mi> are determined along with the calculation of stage temperatures using the E equations. With a consistent set of values for <mi>x_{i,j}</mi>, Tj, and <mi>y_{i,j}</mi>, molar enthalpies are computed for each liquid and vapor stream leaving a stage. Since F1, V1, U1, W1, and L1 are specified, V2 and the condenser duty are readily obtained. Reboiler duty is determined by")

            IObj?.Paragraphs.Add("<m>Q_N=\sum\limits_{j=1}^{N}{(F_jh_{F_j}-U_jh_{L_j}-W_jh_{V_j})}-\sum\limits_{j=1}^{N-1}{(Q_j-V_1h_{V_1}-L_Nh_{L_N})}</m>")

            IObj?.Paragraphs.Add("A new set of Vj tear variables is computed by applying a modified energy balance obtained by")

            IObj?.Paragraphs.Add("<m>\alpha _jV_j+\beta _jV_{j+1}=\gamma _j</m>")

            IObj?.Paragraphs.Add("where")

            IObj?.Paragraphs.Add("<m>\alpha _j = h_{L_{j-1}}-h_{V_j}</m>")

            IObj?.Paragraphs.Add("<m>\beta _j=h_{V_{j+1}}-h_{L_j}</m>")

            IObj?.Paragraphs.Add("<m>\gamma _j =\left[\sum\limits_{m=1}^{j-1}{(F_m-W_m-U_m)-V_1}\right](h_{L_j}-h_{L_{j=1}})+F_j(h_{L_j}-h_{F_j})+W_j(h_{V_j}-h_{L_j})+Q_j</m>")

            IObj?.Paragraphs.Add("and enthalpies are evaluated at the stage temperatures last computed rather than at those used to initiate the iteration.")

            IObj?.Paragraphs.Add("<m>V_j=\frac{\gamma _{j-1}-\alpha _{j-1}V_{j-1}}{\beta _{j-1}} </m>")

            IObj?.Paragraphs.Add("Corresponding liquid flow rates are obtained from")

            IObj?.Paragraphs.Add("<m>L_j=V_{j+1}+\sum\limits_{m=1}^{j}{(F_m-U_m-W_m)-V_1} </m>")

            IObj?.Paragraphs.Add("One convergence criterion is")

            IObj?.Paragraphs.Add("<m>\sum\limits_{j=1}^{N}{\left[\frac{T_j^{(k)}-T_j^{(k-1)}}{T_j^{(k)}}\right]^2+\sum\limits_{j=1}^{N}{\left[\frac{V_j^{(k)}-V_j^{(k-1)}}{V_j^{(k)}} \right]^2 }}\leq \in</m>")

            IObj?.Paragraphs.Add("where T is an absolute temperature and <mi>\in</mi> is some prescribed tolerance. However, Wang and Henke suggest that the following simpler criterion, which is based on successive sets of Tj values only, is adequate.")

            IObj?.Paragraphs.Add("Successive substitution is often employed for iterating the tear variables; that is, values of Tj and Vj are used directly to initiate the next iteration. It is desirable to inspect, and, if necessary, adjust the generated tear variables prior to beginning the next iteration.")

            IObj?.Paragraphs.Add("The BP convergence rate is unpredictable, and can depend on the assumed initial set of Tj values. Cases with high reflux ratios can be more difficult to converge than those with low ratios. Orbach and Crowe describe an extrapolation method for accelerating convergence based on periodic adjustment of the tear variables when their values form geometric progressions during at least four successive iterations.")

            IObj?.Paragraphs.Add("<h2>Input Parameters / Initial Estimates</h2>")

            IObj?.Paragraphs.Add(String.Format("Stage Temperatures: {0}", T.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Stage Pressures: {0}", P.ToMathArrayString))

            IObj?.Paragraphs.Add(String.Format("Feeds: {0}", F.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Vapor Flows: {0}", V.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Liquid Flows: {0}", L.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Vapor Side Draws: {0}", VSS.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Liquid Side Draws: {0}", LSS.ToMathArrayString))

            IObj?.Paragraphs.Add(String.Format("Mixture Compositions: {0}", z.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Liquid Phase Compositions: {0}", x.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Vapor/Liquid2 Phase Compositions: {0}", y.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("K-values: {0}", Kval.ToMathArrayString))

            IObj?.Paragraphs.Add("<h2>Calculated Parameters</h2>")

            Dim doparallel As Boolean = Settings.EnableParallelProcessing

            Dim ic As Integer
            Dim t_error, t_error_ant, vf_error, x_error, xcerror(ns) As Double
            ' Under-relaxation of the bubble-point temperature update: the step in force for this
            ' solve (the column's TemperatureStepFraction, lowered by SolveWithFallbacks on a failure).
            ' 0.5 is the historical half step. Anything outside (0, 1] falls back to it.
            Dim trelax As Double = _trelax
            If trelax <= 0.0 OrElse trelax > 1.0 Then trelax = 0.5
            Dim Tj(ns), Tj_ant(ns), dTj(ns) As Double
            Dim Fj(ns), Lj(ns), Vj(ns), Vj_ant(ns), dVj(ns), xc(ns)(), xc0(ns)(), fcj(ns)(), yc(ns)(), lc(ns)(), vc(ns)(), zc(ns)(), K(ns)(), Kant(ns)() As Double
            Dim Hfj(ns), Hv(ns), Hl(ns) As Double
            Dim VSSj(ns), LSSj(ns) As Double

            Dim rebabs As Boolean = False, refabs As Boolean = False

            If DirectCast(rc, DistillationColumn).ReboiledAbsorber Then rebabs = True
            If DirectCast(rc, DistillationColumn).RefluxedAbsorber Then refabs = True

            'step0

            Dim cv As New SystemsOfUnits.Converter
            Dim spval1, spval2 As Double

            spval1 = specs("C").SpecValue
            spval2 = specs("R").SpecValue

            Select Case specs("C").SType
                Case ColumnSpec.SpecType.Temperature,
                      ColumnSpec.SpecType.Product_Molar_Flow_Rate,
                      ColumnSpec.SpecType.Product_Mass_Flow_Rate,
                      ColumnSpec.SpecType.Heat_Duty,
                      ColumnSpec.SpecType.Component_Molar_Flow_Rate,
                      ColumnSpec.SpecType.Component_Mass_Flow_Rate
                    spval1 = spval1.ConvertToSI(specs("C").SpecUnit)
                Case ColumnSpec.SpecType.Feed_Recovery
                    spval1 /= 100.0
            End Select

            Select Case specs("R").SType
                Case ColumnSpec.SpecType.Temperature,
                      ColumnSpec.SpecType.Product_Molar_Flow_Rate,
                      ColumnSpec.SpecType.Product_Mass_Flow_Rate,
                      ColumnSpec.SpecType.Heat_Duty,
                      ColumnSpec.SpecType.Component_Molar_Flow_Rate,
                      ColumnSpec.SpecType.Component_Mass_Flow_Rate
                    spval2 = spval2.ConvertToSI(specs("R").SpecUnit)
                Case ColumnSpec.SpecType.Feed_Recovery
                    spval2 /= 100.0
            End Select

            'step1

            Dim rr, B, D2 As Double

            'step2

            Dim i, j As Integer

            For i = 0 To ns
                Array.Resize(fcj(i), nc)
                Array.Resize(xc(i), nc)
                Array.Resize(xc0(i), nc)
                Array.Resize(yc(i), nc)
                Array.Resize(lc(i), nc)
                Array.Resize(vc(i), nc)
                Array.Resize(zc(i), nc)
                Array.Resize(zc(i), nc)
                Array.Resize(K(i), nc)
                Array.Resize(Kant(i), nc)
            Next

            For i = 0 To ns
                If eff(i) = 0.0 Then eff(i) = 1.0
                VSSj(i) = VSS(i)
                LSSj(i) = LSS(i)
                Lj(i) = L(i)
                Vj(i) = V(i)
                Tj(i) = T(i)
                K(i) = Kval(i)
                Fj(i) = F(i)
                Hfj(i) = HF(i) / 1000
                fcj(i) = fc(i)
            Next

            Dim sumFHF As Double = 0
            Dim sumF As Double = 0
            Dim sumLSSHl As Double = 0
            Dim sumLSS As Double = 0
            Dim sumVSSHv As Double = 0
            Dim sumVSS As Double = 0
            For i = 0 To ns
                sumF += F(i)
                If i > 0 Then sumLSS += LSS(i)
                sumVSS += VSS(i)
                sumFHF += Fj(i) * Hfj(i)
            Next

            If doparallel Then

                Dim task1 As Task = TaskHelper.Run(Sub() Parallel.For(0, ns + 1,
                                                         Sub(ipar)
                                                             Hl(ipar) = pp.DW_CalcEnthalpy(x(ipar), Tj(ipar), P(ipar), PropertyPackages.State.Liquid) * pp.AUX_MMM(x(ipar)) / 1000
                                                             Hv(ipar) = pp.DW_CalcEnthalpy(y(ipar), Tj(ipar), P(ipar), PropertyPackages.State.Vapor) * pp.AUX_MMM(y(ipar)) / 1000
                                                         End Sub),
                                                      Settings.TaskCancellationTokenSource.Token)
                task1.Wait()

            Else

                For i = 0 To ns
                    IObj?.SetCurrent
                    pp.CurrentMaterialStream.Flowsheet.CheckStatus()
                    Hl(i) = pp.DW_CalcEnthalpy(x(i), Tj(i), P(i), PropertyPackages.State.Liquid) * pp.AUX_MMM(x(i)) / 1000
                    IObj?.SetCurrent
                    Hv(i) = pp.DW_CalcEnthalpy(y(i), Tj(i), P(i), PropertyPackages.State.Vapor) * pp.AUX_MMM(y(i)) / 1000
                Next

            End If

            IObj?.Paragraphs.Add(String.Format("Vapor Enthalpies: {0}", Hv.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Liquid Enthalpies: {0}", Hl.ToMathArrayString))

            If Not rebabs Then
                Select Case specs("C").SType
                    Case ColumnSpec.SpecType.Feed_Recovery
                        LSSj(0) = spval1 * F.SumY
                        rr = Lj(0) / LSSj(0)
                    Case ColumnSpec.SpecType.Product_Mass_Flow_Rate
                        LSSj(0) = spval1 / pp.AUX_MMM(x(0)) * 1000
                        rr = Lj(0) / LSSj(0)
                    Case ColumnSpec.SpecType.Product_Molar_Flow_Rate
                        LSSj(0) = spval1
                        rr = Lj(0) / LSSj(0)
                    Case ColumnSpec.SpecType.Stream_Ratio
                        rr = spval1
                    Case ColumnSpec.SpecType.Heat_Duty
                        Q(0) = spval1
                        LSSj(0) = -Lj(0) - (Q(0) - Vj(1) * Hv(1) - F(0) * Hfj(0) + (Vj(0) + VSSj(0)) * Hv(0)) / Hl(0)
                        rr = Lj(0) / LSSj(0)
                End Select
            Else
                LSSj(0) = 0.0
                rr = (Vj(1) + Fj(0)) / Vj(0) - 1
            End If

            If Not refabs Then
                Select Case specs("R").SType
                    Case ColumnSpec.SpecType.Feed_Recovery
                        B = spval2 * F.SumY
                    Case ColumnSpec.SpecType.Product_Mass_Flow_Rate
                        B = spval2 / pp.AUX_MMM(x(ns)) * 1000
                    Case ColumnSpec.SpecType.Product_Molar_Flow_Rate
                        B = spval2
                    Case ColumnSpec.SpecType.Heat_Duty
                        Q(ns) = -spval2
                        Dim sum3, sum4 As Double
                        sum3 = 0
                        sum4 = 0
                        For i = 0 To ns
                            sum3 += F(i) * Hfj(i) - LSSj(i) * Hl(i) - VSSj(i) * Hv(i)
                        Next
                        sum4 = 0
                        For i = 0 To ns - 1
                            sum4 += Q(i)
                        Next
                        B = (sum3 - sum4 - Vj(0) * Hv(0) - Q(ns)) / Hl(ns)
                End Select
            Else
                'no reboiler: nothing heats the bottom stage, and the overall energy balance with no duty there gives
                'the bottoms (the liquid leaving it was its own estimate, so the bottoms never left the first guess)
                Q(ns) = 0.0
                Dim sum3r, sum4r As Double
                For i = 0 To ns
                    sum3r += F(i) * Hfj(i) - LSSj(i) * Hl(i) - VSSj(i) * Hv(i)
                Next
                For i = 0 To ns - 1
                    sum4r += Q(i)
                Next
                B = (sum3r - sum4r - Vj(0) * Hv(0)) / Hl(ns)
            End If

            If Not rebabs Then
                If condt = Column.condtype.Full_Reflux Then
                    Vj(0) = sumF - B - sumLSS - sumVSS
                    LSSj(0) = 0.0#
                Else
                    D2 = sumF - B - sumLSS - sumVSS - Vj(0)
                    LSSj(0) = D2
                End If
            Else
                Vj(0) = sumF - B - sumLSS - sumVSS
                LSSj(0) = 0.0#
                Lj(ns) = B
            End If

            Dim names = pp.RET_VNAMES().ToList()

            reporter?.AppendLine("========================================================")
            reporter?.AppendLine(String.Format("Initial Estimates"))
            reporter?.AppendLine("========================================================")
            reporter?.AppendLine()

            reporter?.AppendLine("Stage Conditions & Flows")
            reporter?.AppendLine(String.Format("{0,-16}{1,16}{2,16}{3,16}{4,16}{5,16}",
                                                   "Stage", "P (Pa)", "T (K)", "V (mol/s)",
                                                   "L (mol/s)", "LSS (mol/s)"))
            For i = 0 To ns
                reporter?.AppendLine(String.Format("{0,-16}{1,16:G6}{2,16:G6}{3,16:G6}{4,16:G6}{5,16:G6}",
                                                   i + 1, P(i), T(i), V(i), L(i), LSS(i)))
            Next

            reporter?.AppendLine()
            reporter?.AppendLine("Stage Molar Fractions - Vapor")
            reporter?.Append("Stage".PadRight(20))
            For j = 0 To nc - 1
                reporter?.Append(names(j).PadLeft(20))
            Next
            reporter?.Append(vbCrLf)
            For i = 0 To ns
                reporter?.Append((i + 1).ToString().PadRight(20))
                For j = 0 To nc - 1
                    reporter?.Append(y(i)(j).ToString("G6").PadLeft(20))
                Next
                reporter?.Append(vbCrLf)
            Next

            reporter?.AppendLine()
            reporter?.AppendLine("Stage Molar Fractions - Liquid 1")
            reporter?.Append("Stage".PadRight(20))
            For j = 0 To nc - 1
                reporter?.Append(names(j).PadLeft(20))
            Next
            reporter?.Append(vbCrLf)
            For i = 0 To ns
                reporter?.Append((i + 1).ToString().PadRight(20))
                For j = 0 To nc - 1
                    reporter?.Append(x(i)(j).ToString("G6").PadLeft(20))
                Next
                reporter?.Append(vbCrLf)
            Next

            reporter?.AppendLine()
            reporter?.AppendLine()

            'step3

            Dim af As Double = 1.0
            Dim maxDT As Double = 50.0

            Dim Kfac(ns) As Double
            ' The wide-boiling path (Mode 1) moves the temperatures by Broyden steps and recomputes K at them, so
            ' its stages are not at their bubble points until it converges; its exit also asks the bubble point
            ' equation to hold, since small steps alone can stop it on a profile that is still off (a demethanizer
            ' left with sum K x - 1 = 0.015 and its bottoms 4 K too warm).
            Dim bpres As Double = 0.0
            Dim bptol As Double = Math.Min(tolerance, 0.0001)

            Dim fx(ns), xtj(ns), dfdx(ns, ns), fxb(ns), xtjb(ns), dxtj(ns) As Double

            Dim t_error_hist As New List(Of Double)

            ' A stage whose bubble point cannot be found in a sweep keeps its temperature for that
            ' sweep, and the iteration cannot end on such a sweep.
            Dim bpfailed As Boolean = False
            Dim vf_error_hist As New List(Of Double)
            Dim dt_error_hist As New List(Of Double)

            'internal loop

            ic = 0
            Do

                IObj?.SetCurrent()

                Dim IObj2 As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

                Inspector.Host.CheckAndAdd(IObj2, "", "Solve", "Bubble-Point (BP) Internal Loop #" & ic, "Wang-Henke Bubble-Point (BP) Method for Distillation", True)

                Dim il_err As Double = 0.0#
                Dim il_err_ant As Double = 0.0#
                Dim num, denom, x0, fx0 As New ArrayList

                'step4

                'find component liquid flows by the tridiagonal matrix method

                IObj2?.Paragraphs.Add(String.Format("Find component liquid flows by the tridiagonal matrix method"))
                IObj2?.Paragraphs.Add(String.Format("Calculating TDM A, B, C, D"))

                Dim at(nc - 1)(), bt(nc - 1)(), ct(nc - 1)(), dt(nc - 1)(), xt(nc - 1)() As Double

                For i = 0 To nc - 1
                    Array.Resize(at(i), ns + 1)
                    Array.Resize(bt(i), ns + 1)
                    Array.Resize(ct(i), ns + 1)
                    Array.Resize(dt(i), ns + 1)
                    Array.Resize(xt(i), ns + 1)
                Next

                For i = 0 To ns
                    For j = 1 To nc
                        If Double.IsNaN(K(i)(j - 1)) Or Double.IsInfinity(K(i)(j - 1)) Then K(i)(j - 1) = pp.AUX_PVAPi(j - 1, Tj(i)) / P(i)
                    Next
                Next

                Dim sum1(ns), sum2(ns) As Double

                For i = 0 To ns
                    sum1(i) = 0
                    sum2(i) = 0
                    For j = 0 To i
                        sum1(i) += Fj(j) - LSSj(j) - VSSj(j)
                    Next
                    If i > 0 Then
                        For j = 0 To i - 1
                            sum2(i) += Fj(j) - LSSj(j) - VSSj(j)
                        Next
                    End If
                Next

                ' Murphree stage efficiencies: the vapour leaving stage i is y = E K x + (1 - E) y(i+1),
                ' taken with the compositions of the last pass, and the balances below use the effective
                ' K = y / x of that vapour. A reboiler has no vapour from below and stays at equilibrium;
                ' a bottom stage without one takes its feed as that vapour. With every efficiency at 1
                ' this is K itself.
                Dim Ke(ns)() As Double
                For i = 0 To ns
                    Ke(i) = DirectCast(K(i).Clone(), Double())
                    If i = ns AndAlso Not (refabs AndAlso Fj(ns) > 0.0) Then Continue For
                    For j = 0 To nc - 1
                        If Ef(_effc, eff, i, j) <> 1.0 AndAlso xc(i)(j) > 0.0 Then
                            Dim ystar As Double = K(i)(j) * xc(i)(j)
                            Dim ynext As Double = If(i < ns, yc(i + 1)(j), fcj(ns)(j))
                            Dim e As Double = Ef(_effc, eff, i, j, ystar, ynext)
                            Ke(i)(j) = (e * ystar + (1.0 - e) * ynext) / xc(i)(j)
                        End If
                    Next
                Next

                For i = 0 To nc - 1
                    For j = 0 To ns
                        dt(i)(j) = -Fj(j) * fcj(j)(i)
                        If j < ns Then
                            bt(i)(j) = -(Vj(j + 1) + sum1(j) - Vj(0) + LSSj(j) + (Vj(j) + VSSj(j)) * Ke(j)(i))
                        Else
                            bt(i)(j) = -(sum1(j) - Vj(0) + LSSj(j) + (Vj(j) + VSSj(j)) * Ke(j)(i))
                        End If
                        'tdma solve
                        If j < ns Then ct(i)(j) = Vj(j + 1) * Ke(j + 1)(i)
                        If j > 0 Then at(i)(j) = Vj(j) + sum2(j) - Vj(0)
                    Next
                Next

                'solve matrices

                IObj2?.Paragraphs.Add(String.Format("Calling TDM Solver to calculate liquid phase compositions"))

                IObj2?.SetCurrent()

                IObj2?.Paragraphs.Add(String.Format("A: {0}", at.ToMathArrayString))

                IObj2?.Paragraphs.Add(String.Format("B: {0}", bt.ToMathArrayString))

                IObj2?.Paragraphs.Add(String.Format("C: {0}", ct.ToMathArrayString))

                IObj2?.Paragraphs.Add(String.Format("D: {0}", dt.ToMathArrayString))

                'tomich

                If doparallel Then

                    Dim t1 As Task = TaskHelper.Run(Sub() Parallel.For(0, nc,
                                                                 Sub(ipar)
                                                                     xt(ipar) = Tomich.TDMASolve(at(ipar), bt(ipar), ct(ipar), dt(ipar))
                                                                 End Sub),
                                                      Settings.TaskCancellationTokenSource.Token)
                    t1.Wait()

                Else
                    For i = 0 To nc - 1
                        IObj2?.SetCurrent()
                        IObj2?.Paragraphs.Add(String.Format("Calling TDM Solver for Stage #{0}...", i + 1))
                        xt(i) = Tomich.TDMASolve(at(i), bt(i), ct(i), dt(i))
                    Next
                End If

                IObj2?.SetCurrent()

                IObj2?.Paragraphs.Add(String.Format("TDM solved successfully."))

                Dim sumx(ns), sumy(ns) As Double

                For i = 0 To ns
                    sumx(i) = 0
                    For j = 0 To nc - 1
                        lc(i)(j) = xt(j)(i)
                        If lc(i)(j) < 0.0# Then
                            lc(i)(j) = -lc(i)(j)
                        End If
                        sumx(i) += lc(i)(j)
                    Next
                Next

                If ic > 0 Then
                    x_error = 0.0
                    For i = 0 To ns
                        xcerror(i) = 0.0
                        For j = 0 To nc - 1
                            xc0(i)(j) = xc(i)(j)
                            If sumx(i) > 0.0# Then
                                xc(i)(j) = lc(i)(j) / sumx(i)
                                ' Largest absolute change in any stage composition this sweep. The exit
                                ' test refuses to converge while the stages are still moving: a diverging
                                ' wide-boiling column can otherwise land on a repeated temperature profile
                                ' with the compositions still swinging and be reported converged (issue #69).
                                ' A stage with no liquid is skipped, since xc is not normalised there.
                                If Math.Abs(xc(i)(j) - xc0(i)(j)) > x_error Then
                                    x_error = Math.Abs(xc(i)(j) - xc0(i)(j))
                                End If
                            Else
                                xc(i)(j) = yc(i)(j) / K(i)(j)
                            End If
                        Next
                        xcerror(i) = lc(i).Sum - 1.0
                    Next
                Else
                    For i = 0 To ns
                        'the estimates may share one array between stages (a single-phase
                        'flash hands back its input), and xc is updated in place below
                        xc(i) = DirectCast(x(i).Clone(), Double())
                    Next
                End If

                IObj2?.Paragraphs.Add(String.Format("l: {0}", lc.ToMathArrayString))

                IObj2?.Paragraphs.Add(String.Format("L: {0}", Lj.ToMathArrayString))

                IObj2?.Paragraphs.Add(String.Format("x: {0}", xc.ToMathArrayString))

                Dim tmp As Object

                'calculate new temperatures

                ' Full reflux at a zero reflux ratio (a column with no condenser): no liquid leaves
                ' stage 0 and, with no feed there, the vapour from the top tray passes through it. The
                ' stage-0 liquid is then only the one in equilibrium with that vapour at the stage's
                ' last temperature, so its bubble point gives back whatever temperature the stage had
                ' and fixes nothing. The stage takes the top tray's temperature and K values instead
                ' (the dew point of its vapour), as in the Naphtali-Sandholm solver.
                Dim noliq0 As Boolean = Not rebabs AndAlso condt = Column.condtype.Full_Reflux AndAlso rr <= 0.0 AndAlso Fj(0) = 0.0

                bpfailed = False

                For i = 0 To ns
                    Tj_ant(i) = Tj(i)
                Next

                IObj2?.Paragraphs.Add("Calculating new temperatures...")

                If Mode = 0 Or ic = 0 Then

                    If doparallel Then

                        Dim t1 As Task = TaskHelper.Run(Sub()
                                                            Parallel.For(0, ns + 1,
                                                                     Sub(ipar)
                                                                         If ipar = 0 AndAlso noliq0 Then Exit Sub
                                                                         Try
                                                                             If rc.IsThreePhaseStage(ipar) Then
                                                                                 'two liquids: bubble point of the total liquid from the apparent K-values
                                                                                 Dim Kb As Double() = Nothing
                                                                                 Tj(ipar) = rc.StageBubbleTemperature(pp, ipar, xc(ipar), P(ipar), Tj(ipar), Kb)
                                                                                 Kant(ipar) = K(ipar)
                                                                                 K(ipar) = Kb
                                                                             Else
                                                                                 Dim tmpvar As Object = flashalgs(ipar).Flash_PV(xc(ipar), P(ipar), 0.0, Tj(ipar), pp, True, K(ipar))
                                                                                 Tj(ipar) = tmpvar(4)
                                                                                 Kant(ipar) = K(ipar)
                                                                                 K(ipar) = tmpvar(6)
                                                                             End If
                                                                             If Tj(ipar) < 0.0 Or Double.IsNaN(Tj(ipar)) Then
                                                                                 Tj(ipar) = Tj_ant(ipar)
                                                                                 K(ipar) = Kant(ipar)
                                                                             End If
                                                                         Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                                                                             'the stage keeps its temperature and K values for this sweep
                                                                             bpfailed = True
                                                                         End Try
                                                                     End Sub)
                                                        End Sub,
                                                          Settings.TaskCancellationTokenSource.Token)
                        t1.Wait()

                    Else

                        For i = 0 To ns
                            IObj2?.SetCurrent
                            pp.CurrentMaterialStream.Flowsheet.CheckStatus()
                            If i = 0 AndAlso noliq0 Then Continue For
                            If rc.IsThreePhaseStage(i) Then
                                'two liquids: bubble point of the total liquid from the apparent K-values
                                Dim Kb As Double() = Nothing
                                Try
                                    Dim Tb = rc.StageBubbleTemperature(pp, i, xc(i), P(i), Tj(i), Kb)
                                    Kant(i) = K(i)
                                    Tj(i) = Tb
                                    K(i) = Kb
                                Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                                    bpfailed = True
                                    Continue For
                                End Try
                            Else
                                Try
                                    tmp = flashalgs(i).Flash_PV(xc(i), P(i), 0.0, Tj(i), pp, True, K(i))
                                Catch ex As Exception When Not TypeOf ex Is OperationCanceledException
                                    'the stage keeps its temperature and K values for this sweep
                                    bpfailed = True
                                    Continue For
                                End Try
                                Tj(i) = tmp(4)
                                Kant(i) = K(i)
                                K(i) = tmp(6)
                            End If
                            If Tj(i) < 0.0 Or Double.IsNaN(Tj(i)) Then
                                Tj(i) = Tj_ant(i)
                                K(i) = Kant(i)
                            End If
                        Next
                    End If

                    Tj(0) = Tj(0) - _subcoolingdeltat

                    dTj = Tj.SubtractY(Tj_ant)

                    'check Kvalues

                    For i = 0 To ns
                        Kfac(i) = K(i).MaxY_NonZero(xc(i)) / K(i).MinY_NonZero(xc(i))
                    Next

                    If dTj.AbsY.Max > maxDT Then af = maxDT / dTj.AbsY.Max Else af = 1.0

                    If maxDT < 50 Then
                        For i = 0 To ns
                            Tj(i) = Tj_ant(i) + af * dTj(i)
                            If Tj(i) < 0.0 Or Double.IsNaN(Tj(i)) Then
                                Tj(i) = Tj_ant(i)
                                K(i) = Kant(i)
                            End If
                        Next
                    Else
                        'If ic < 5 Or ic > 100 Then
                        For i = 0 To ns
                            Tj(i) = trelax * Tj(i) + (1.0 - trelax) * Tj_ant(i)
                        Next
                        'End If
                    End If

                Else

                    For i = 0 To ns
                        fx(i) = 1 - K(i).MultiplyY(xc(i)).SumY()
                    Next

                    xtj = Tj

                    If ic < 3 Then

                        For i = 0 To ns
                            For j = 0 To ns
                                If i = j Then dfdx(i, j) = 1 Else dfdx(i, j) = 0
                            Next
                        Next

                        Broyden.broydn(ns, xtj, fx, dxtj, xtjb, fxb, dfdx, 0)

                    Else

                        Broyden.broydn(ns, xtj, fx, dxtj, xtjb, fxb, dfdx, 1)

                    End If

                    If Kfac.Max > 10000 Then
                        'wide boiling mixture.
                        maxDT = 5
                    Else
                        maxDT = 50
                    End If

                    If dxtj.AbsY.Max > maxDT Then af = maxDT / dxtj.AbsY.Max Else af = 1.0

                    For i = 0 To ns
                        Tj(i) = Tj(i) + af * dxtj(i)
                        If Tj(i) < 0.0 Or Double.IsNaN(Tj(i)) Then
                            Tj(i) = Tj_ant(i)
                            K(i) = Kant(i)
                        End If
                    Next

                    dTj = Tj.SubtractY(Tj_ant)

                    If doparallel Then

                        Dim t1 As Task = TaskHelper.Run(Sub()
                                                            Parallel.For(0, ns + 1,
                                                                     Sub(ipar)
                                                                         If ipar = 0 Then
                                                                             If pp.ShouldUseKvalueMethod2 Then
                                                                                 K(ipar) = pp.DW_CalcKvalue(xc(ipar).MultiplyConstY(Lj(ipar)).AddY(yc(ipar).MultiplyConstY(Vj(ipar))).MultiplyConstY(1 / (Lj(ipar) + Vj(ipar))), Tj(ipar) - _subcoolingdeltat, P(ipar))
                                                                             Else
                                                                                 K(ipar) = rc.StageKvalues(pp, ipar, xc(ipar), yc(ipar), Tj(ipar) - _subcoolingdeltat, P(ipar))
                                                                             End If
                                                                         Else
                                                                             If pp.ShouldUseKvalueMethod2 Then
                                                                                 K(ipar) = pp.DW_CalcKvalue(xc(ipar).MultiplyConstY(Lj(ipar)).AddY(yc(ipar).MultiplyConstY(Vj(ipar))).MultiplyConstY(1 / (Lj(ipar) + Vj(ipar))), Tj(ipar), P(ipar))
                                                                             Else
                                                                                 K(ipar) = rc.StageKvalues(pp, ipar, xc(ipar), yc(ipar), Tj(ipar), P(ipar))
                                                                             End If
                                                                         End If
                                                                     End Sub)
                                                        End Sub,
                                                          Settings.TaskCancellationTokenSource.Token)
                        t1.Wait()

                    Else

                        For i = 0 To ns
                            Kant(i) = K(i)
                            If i = 0 Then
                                If pp.ShouldUseKvalueMethod3 Then
                                    K(i) = pp.DW_CalcKvalue3(xc(i).MultiplyConstY(Lj(i)), (yc(i).MultiplyConstY(Vj(i))).MultiplyConstY(1 / (Lj(i) + Vj(i))), Tj(i) - _subcoolingdeltat, P(i))
                                ElseIf pp.ShouldUseKvalueMethod2 Then
                                    K(i) = pp.DW_CalcKvalue(xc(i).MultiplyConstY(Lj(i)).AddY(yc(i).MultiplyConstY(Vj(i))).MultiplyConstY(1 / (Lj(i) + Vj(i))), Tj(i) - _subcoolingdeltat, P(i))
                                Else
                                    K(i) = rc.StageKvalues(pp, i, xc(i), yc(i), Tj(i) - _subcoolingdeltat, P(i))
                                End If
                            Else
                                If pp.ShouldUseKvalueMethod3 Then
                                    K(i) = pp.DW_CalcKvalue3(xc(i).MultiplyConstY(Lj(i)), (yc(i).MultiplyConstY(Vj(i))).MultiplyConstY(1 / (Lj(i) + Vj(i))), Tj(i), P(i))
                                ElseIf pp.ShouldUseKvalueMethod2 Then
                                    K(i) = pp.DW_CalcKvalue(xc(i).MultiplyConstY(Lj(i)).AddY(yc(i).MultiplyConstY(Vj(i))).MultiplyConstY(1 / (Lj(i) + Vj(i))), Tj(i), P(i))
                                Else
                                    K(i) = rc.StageKvalues(pp, i, xc(i), yc(i), Tj(i), P(i))
                                End If
                            End If
                        Next
                    End If

                End If

                If noliq0 Then
                    Tj(0) = Tj(1)
                    K(0) = DirectCast(K(1).Clone(), Double())
                End If

                If Mode <> 0 Then
                    bpres = 0.0
                    For i = 0 To ns
                        If i = 0 AndAlso noliq0 Then Continue For
                        bpres = Math.Max(bpres, Math.Abs(1.0 - K(i).MultiplyY(xc(i)).SumY()))
                    Next
                End If

                For i = 0 To ns
                    If Double.IsNaN(Tj(i)) Or Double.IsInfinity(Tj(i)) Then
                        Tj(i) = Tj_ant(i)
                    End If
                    For j = 0 To nc - 1
                        If Double.IsNaN(K(i)(j)) Then
                            K(i)(j) = pp.AUX_PVAPi(j, Tj(i)) / P(i)
                        End If
                    Next
                Next

                IObj2?.Paragraphs.Add(String.Format("Updated Temperatures: {0}", Tj.ToMathArrayString))

                t_error_ant = t_error
                t_error = Tj.SubtractY(Tj_ant).AbsSqrSumY

                t_error_hist.Add(t_error)
                dt_error_hist.Add(t_error - t_error_ant)

                IObj2?.Paragraphs.Add(String.Format("Temperature error: {0}", t_error))

                For i = ns To 0 Step -1
                    sumy(i) = 0
                    For j = 0 To nc - 1
                        If i < ns Then
                            Dim ej = Ef(_effc, eff, i, j, K(i)(j) * xc(i)(j), yc(i + 1)(j))
                            yc(i)(j) = ej * K(i)(j) * xc(i)(j) + (1 - ej) * yc(i + 1)(j)
                        ElseIf refabs AndAlso Fj(ns) > 0.0 Then
                            'no reboiler: the bottom stage's feed is the vapour from below
                            Dim ej = Ef(_effc, eff, i, j, K(i)(j) * xc(i)(j), fcj(ns)(j))
                            yc(i)(j) = ej * K(i)(j) * xc(i)(j) + (1 - ej) * fcj(ns)(j)
                        Else
                            yc(i)(j) = K(i)(j) * xc(i)(j)
                        End If
                        sumy(i) += yc(i)(j)
                    Next
                Next

                For i = 0 To ns
                    For j = 0 To nc - 1
                        yc(i)(j) = yc(i)(j) / sumy(i)
                    Next
                Next

                IObj2?.Paragraphs.Add(String.Format("y: {0}", yc.ToMathArrayString))

                If doparallel Then

                    Dim t1 As Task = TaskHelper.Run(Sub() Parallel.For(0, ns + 1,
                                                                                     Sub(ipar)
                                                                                         Hl(ipar) = pp.DW_CalcEnthalpy(xc(ipar), Tj(ipar), P(ipar), PropertyPackages.State.Liquid) * pp.AUX_MMM(xc(ipar)) / 1000
                                                                                     End Sub),
                                                      Settings.TaskCancellationTokenSource.Token)

                    Dim t2 As Task = TaskHelper.Run(Sub() Parallel.For(0, ns + 1,
                                                                                     Sub(ipar)
                                                                                         Hv(ipar) = pp.DW_CalcEnthalpy(yc(ipar), Tj(ipar), P(ipar), PropertyPackages.State.Vapor) * pp.AUX_MMM(yc(ipar)) / 1000
                                                                                     End Sub),
                                                      Settings.TaskCancellationTokenSource.Token)
                    Task.WaitAll(t1, t2)

                Else
                    For i = 0 To ns
                        IObj2?.SetCurrent
                        pp.CurrentMaterialStream.Flowsheet.CheckStatus()
                        Hl(i) = pp.DW_CalcEnthalpy(xc(i), Tj(i), P(i), PropertyPackages.State.Liquid) * pp.AUX_MMM(xc(i)) / 1000
                        IObj2?.SetCurrent
                        Hv(i) = pp.DW_CalcEnthalpy(yc(i), Tj(i), P(i), PropertyPackages.State.Vapor) * pp.AUX_MMM(yc(i)) / 1000
                    Next
                End If

                'handle specs

                If Not rebabs Then
                    Select Case specs("C").SType
                        Case ColumnSpec.SpecType.Feed_Recovery
                            LSSj(0) = spval1 * F.SumY
                            rr = Lj(0) / LSSj(0)
                        Case ColumnSpec.SpecType.Product_Mass_Flow_Rate
                            LSSj(0) = spval1 / pp.AUX_MMM(xc(0)) * 1000
                            rr = Lj(0) / LSSj(0)
                        Case ColumnSpec.SpecType.Product_Molar_Flow_Rate
                            LSSj(0) = spval1
                            rr = Lj(0) / LSSj(0)
                        Case ColumnSpec.SpecType.Stream_Ratio
                            rr = spval1
                        Case ColumnSpec.SpecType.Heat_Duty
                            Q(0) = spval1
                            LSSj(0) = -Lj(0) - (Q(0) - Vj(1) * Hv(1) - F(0) * Hfj(0) + (Vj(0) + VSSj(0)) * Hv(0)) / Hl(0)
                            rr = Lj(0) / LSSj(0)
                    End Select
                Else
                    LSSj(0) = 0.0
                    rr = (Vj(1) + Fj(0)) / Vj(0) - 1
                End If

                If Not refabs Then
                    Select Case specs("R").SType
                        Case ColumnSpec.SpecType.Feed_Recovery
                            B = spval2 * F.SumY
                        Case ColumnSpec.SpecType.Product_Mass_Flow_Rate
                            B = spval2 / pp.AUX_MMM(xc(ns)) * 1000
                        Case ColumnSpec.SpecType.Product_Molar_Flow_Rate
                            B = spval2
                        'Case ColumnSpec.SpecType.Stream_Ratio
                        '    B = Vj(ns) / spval2
                        Case ColumnSpec.SpecType.Heat_Duty
                            Q(ns) = -spval2
                            Dim sum3, sum4 As Double
                            sum3 = 0
                            sum4 = 0
                            For i = 0 To ns
                                sum3 += F(i) * Hfj(i) - LSSj(i) * Hl(i) - VSSj(i) * Hv(i)
                            Next
                            sum4 = 0
                            For i = 0 To ns - 1
                                sum4 += Q(i)
                            Next
                            B = (sum3 - sum4 - Vj(0) * Hv(0) - Q(ns)) / Hl(ns)
                    End Select
                Else
                    'no reboiler: nothing heats the bottom stage, and the overall energy balance with no duty there gives
                    'the bottoms (the liquid leaving it was its own estimate, so the bottoms never left the first guess)
                    Q(ns) = 0.0
                    Dim sum3r, sum4r As Double
                    For i = 0 To ns
                        sum3r += F(i) * Hfj(i) - LSSj(i) * Hl(i) - VSSj(i) * Hv(i)
                    Next
                    For i = 0 To ns - 1
                        sum4r += Q(i)
                    Next
                    B = (sum3r - sum4r - Vj(0) * Hv(0)) / Hl(ns)
                End If

                sumF = 0
                sumLSS = 0
                sumVSS = 0
                For i = 0 To ns
                    sumF += F(i)
                    If i > 0 Then sumLSS += LSS(i)
                    sumVSS += VSS(i)
                Next

                If condt = Column.condtype.Full_Reflux Or rebabs Then
                    Vj(0) = sumF - B - sumLSS - sumVSS
                    If Vj(0) < 0 Then Vj(0) = -Vj(0)
                    LSSj(0) = 0.0
                Else
                    LSSj(0) = sumF - B - sumLSS - sumVSS - Vj(0)
                End If

                'reboiler and condenser heat duties

                Dim alpha(ns), beta(ns), gamma(ns) As Double

                For i = 0 To ns
                    sum1(i) = 0
                    sum2(i) = 0
                    For j = 0 To i
                        sum1(i) += Fj(j) - LSSj(j) - VSSj(j)
                    Next
                    If i > 0 Then
                        For j = 0 To i - 1
                            sum2(i) += Fj(j) - LSSj(j) - VSSj(j)
                        Next
                    End If
                Next

                For j = 1 To ns
                    gamma(j) = (sum2(j) - Vj(0)) * (Hl(j) - Hl(j - 1)) + Fj(j) * (Hl(j) - Hfj(j)) + VSSj(j) * (Hv(j) - Hl(j)) + Q(j)
                    alpha(j) = Hl(j - 1) - Hv(j)
                    If j < ns Then beta(j) = Hv(j + 1) - Hl(j)
                Next

                'solve matrices

                For i = 0 To ns
                    Vj_ant(i) = Vj(i)
                Next

                If Not rebabs Then
                    If Not condt = Column.condtype.Full_Reflux Then
                        Vj(0) = V(0)
                        Vj(1) = (rr + 1) * LSSj(0) - Fj(0) + Vj(0)
                    Else
                        Vj(1) = (rr + 1) * Vj(0) - Fj(0)
                    End If
                Else
                    Vj(1) = Lj(0) - F(0) + LSSj(0) + VSSj(0) + Vj(0)
                End If

                For i = 2 To ns
                    Vj(i) = (gamma(i - 1) - alpha(i - 1) * Vj(i - 1)) / beta(i - 1)
                    If Vj(i) < 0 Then Vj(i) = 0.0000000001
                Next

                vf_error = Vj.SubtractY(Vj_ant).DivideY(Vj_ant.AddConstY(0.0000000001)).AbsSqrSumY
                vf_error_hist.Add(vf_error)

                'Ljs
                For i = 0 To ns
                    If i < ns Then
                        If i = 0 Then
                            If rebabs Then
                                Lj(0) = (Vj(1) * Hv(1) + F(0) * Hfj(0) - (Vj(0) + VSSj(0)) * Hv(0) - LSSj(0) * Hl(0)) / Hl(0)
                            Else
                                If LSSj(0) > 0.0 Then
                                    Lj(0) = rr * LSSj(0)
                                Else
                                    Lj(i) = Vj(i + 1) + sum1(i) - Vj(0)
                                End If
                            End If
                        Else
                            Lj(i) = Vj(i + 1) + sum1(i) - Vj(0)
                        End If
                    Else
                        Lj(i) = sum1(i) - Vj(0)
                    End If
                    If Lj(i) < 0.0# Then Lj(i) = 0.0001 * Fj.Sum
                Next

                IObj2?.Paragraphs.Add(String.Format("alpha: {0}", alpha.ToMathArrayString))

                IObj2?.Paragraphs.Add(String.Format("beta: {0}", beta.ToMathArrayString))

                IObj2?.Paragraphs.Add(String.Format("gamma: {0}", gamma.ToMathArrayString))

                IObj2?.Paragraphs.Add(String.Format("Updated L: {0}", Lj.ToMathArrayString))

                IObj2?.Paragraphs.Add(String.Format("Updated V: {0}", Vj.ToMathArrayString))

                IObj2?.Paragraphs.Add(String.Format("Updated LSS: {0}", LSSj.ToMathArrayString))

                IObj2?.Paragraphs.Add(String.Format("Updated VSS: {0}", VSSj.ToMathArrayString))

                'reboiler and condenser heat duties
                Select Case coltype
                    Case Column.ColType.DistillationColumn
                        If Not specs("C").SType = ColumnSpec.SpecType.Heat_Duty Then
                            Q(0) = (Vj(1) * Hv(1) + F(0) * Hfj(0) - (Lj(0) + LSSj(0)) * Hl(0) - (Vj(0) + VSSj(0)) * Hv(0))
                        End If
                        If Not specs("R").SType = ColumnSpec.SpecType.Heat_Duty Then
                            Dim sum3, sum4 As Double
                            sum3 = 0
                            sum4 = 0
                            For i = 0 To ns
                                sum3 += F(i) * Hfj(i) - LSSj(i) * Hl(i) - VSSj(i) * Hv(i)
                            Next
                            For i = 0 To ns - 1
                                sum4 += Q(i)
                            Next
                            Q(ns) = sum3 - sum4 - Vj(0) * Hv(0) - Lj(ns) * Hl(ns)
                        End If
                        If rebabs Then Q(0) = 0.0
                        If refabs Then Q(ns) = 0.0
                    Case Column.ColType.AbsorptionColumn
                        'use provided values
                    Case Column.ColType.RefluxedAbsorber
                        If Not specs("C").SType = ColumnSpec.SpecType.Heat_Duty Then
                            Q(0) = (Vj(1) * Hv(1) + F(0) * Hfj(0) - (Lj(0) + LSSj(0)) * Hl(0) - (Vj(0) + VSSj(0)) * Hv(0))
                        End If
                    Case Column.ColType.ReboiledAbsorber
                        If Not specs("R").SType = ColumnSpec.SpecType.Heat_Duty Then
                            Q(ns) = (Lj(ns - 1) * Hl(ns - 1) + F(ns) * Hfj(ns) - (Lj(ns) + LSSj(ns)) * Hl(ns) - (Vj(ns) + VSSj(ns)) * Hv(ns))
                        End If
                End Select

                IObj2?.Paragraphs.Add(String.Format("Updated Q: {0}", Q.ToMathArrayString))

                ic = ic + 1

                If Not IdealH And Not IdealK Then
                    If ic >= maxits Then

                        reporter?.AppendLine("========================================================")
                        reporter?.AppendLine("Error Function Progression")
                        reporter?.AppendLine("========================================================")
                        reporter?.AppendLine()

                        reporter?.AppendLine(String.Format("{0,-16}{1,26}", "Iteration", "Temperature Error", "Vapor Flow Error"))
                        For i = 0 To t_error_hist.Count - 1
                            reporter?.AppendLine(String.Format("{0,-16}{1,26:G6}{2,26:G6}", i + 1, t_error_hist(i), vf_error_hist(i)))
                        Next

                        reporter?.AppendLine("========================================================")
                        reporter?.AppendLine("Convergence Error!")
                        reporter?.AppendLine("========================================================")
                        reporter?.AppendLine()

                        reporter?.AppendLine(pp.CurrentMaterialStream.Flowsheet.GetTranslatedString("DCMaxIterationsReached"))

                        If rc.CreateSolverConvergengeReport Then rc.ColumnSolverConvergenceReport = reporter.ToString()

                        Throw New Exception(pp.CurrentMaterialStream.Flowsheet.GetTranslatedString("DCMaxIterationsReached"))

                    End If
                End If
                If Not Tj.IsValid Or Not Vj.IsValid Or Not Lj.IsValid Then

                    reporter?.AppendLine("========================================================")
                    reporter?.AppendLine("Error Function Progression")
                    reporter?.AppendLine("========================================================")
                    reporter?.AppendLine()

                    reporter?.AppendLine(String.Format("{0,-16}{1,26}", "Iteration", "Temperature Error", "Vapor Flow Error"))
                    For i = 0 To t_error_hist.Count - 1
                        reporter?.AppendLine(String.Format("{0,-16}{1,26:G6}{2,26:G6}", i + 1, t_error_hist(i), vf_error_hist(i)))
                    Next

                    reporter?.AppendLine("========================================================")
                    reporter?.AppendLine("Convergence Error!")
                    reporter?.AppendLine("========================================================")
                    reporter?.AppendLine()

                    reporter?.AppendLine(pp.CurrentMaterialStream.Flowsheet.GetTranslatedString("DCGeneralError"))

                    If rc.CreateSolverConvergengeReport Then rc.ColumnSolverConvergenceReport = reporter.ToString()

                    Throw New Exception(pp.CurrentMaterialStream.Flowsheet.GetTranslatedString("DCGeneralError"))

                End If

                If ic = stopatitnumber - 1 Then Exit Do

                pp.CurrentMaterialStream.Flowsheet.CheckStatus()

                Calculator.WriteToConsole("Bubble Point solver T error = " & t_error, 1)

                IObj2?.Close()

                reporter?.AppendLine("========================================================")
                reporter?.AppendLine(String.Format("Updated variables after iteration {0}", ic))
                reporter?.AppendLine("========================================================")
                reporter?.AppendLine()

                reporter?.AppendLine("Stage Conditions & Flows")
                reporter?.AppendLine(String.Format("{0,-16}{1,16}{2,16}{3,16}{4,16}{5,16}",
                                                   "Stage", "P (Pa)", "T (K)", "V (mol/s)",
                                                   "L (mol/s)", "LSS (mol/s)"))
                For i = 0 To ns
                    reporter?.AppendLine(String.Format("{0,-16}{1,16:G6}{2,16:G6}{3,16:G6}{4,16:G6}{5,16:G6}",
                                                   i + 1, P(i), Tj(i), Vj(i), Lj(i), LSSj(i)))
                Next

                reporter?.AppendLine()
                reporter?.AppendLine("Stage Molar Fractions - Vapor")
                reporter?.Append("Stage".PadRight(20))
                For j = 0 To nc - 1
                    reporter?.Append(names(j).PadLeft(20))
                Next
                reporter?.Append(vbCrLf)
                For i = 0 To ns
                    reporter?.Append((i + 1).ToString().PadRight(20))
                    For j = 0 To nc - 1
                        reporter?.Append(yc(i)(j).ToString("G6").PadLeft(20))
                    Next
                    reporter?.Append(vbCrLf)
                Next

                reporter?.AppendLine()
                reporter?.AppendLine("Stage Molar Fractions - Liquid 1")
                reporter?.Append("Stage".PadRight(20))
                For j = 0 To nc - 1
                    reporter?.Append(names(j).PadLeft(20))
                Next
                reporter?.Append(vbCrLf)
                For i = 0 To ns
                    reporter?.Append((i + 1).ToString().PadRight(20))
                    For j = 0 To nc - 1
                        reporter?.Append(xc(i)(j).ToString("G6").PadLeft(20))
                    Next
                    reporter?.Append(vbCrLf)
                Next

                reporter?.AppendLine()
                reporter?.AppendLine()
                reporter?.AppendLine(String.Format("Temperature Error: {0} [tol: {1}]", t_error, tolerance * ns / 100))
                reporter?.AppendLine(String.Format("Vapor Flow Error: {0} [tol: {1}]", vf_error, tolerance * ns / 100))
                reporter?.AppendLine()
                reporter?.AppendLine()

            Loop Until (t_error + vf_error) < tolerance * ns / 100 And x_error < tolerance And ic > 1 And Not bpfailed And (Mode = 0 OrElse bpres < bptol)

            'check mass balance
            For i = 0 To ns
                Dim haderror = False
                If Math.Abs(yc(i).SumY - 1.0) > 0.001 Then
                    haderror = True
                End If
                If Math.Abs(xc(i).SumY - 1.0) > 0.001 Then
                    haderror = True
                End If
                If Lj(i) < 0.0 Or Vj(i) < 0.0 Or LSSj(i) < 0.0 Then
                    haderror = True
                End If
                If haderror Then
                    reporter?.AppendLine("========================================================")
                    reporter?.AppendLine("Error Function Progression")
                    reporter?.AppendLine("========================================================")
                    reporter?.AppendLine()
                    reporter?.AppendLine(String.Format("{0,-16}{1,26}", "Iteration", "Temperature Error", "Vapor Flow Error"))
                    For j = 0 To t_error_hist.Count - 1
                        reporter?.AppendLine(String.Format("{0,-16}{1,26:G6}{2,26:G6}", i + 1, t_error_hist(j), vf_error_hist(j)))
                    Next
                    reporter?.AppendLine("========================================================")
                    reporter?.AppendLine("Convergence Error!")
                    reporter?.AppendLine("========================================================")
                    reporter?.AppendLine()
                    reporter?.AppendLine("Could not converge to a valid solution. Please check the column specs")
                    If rc.CreateSolverConvergengeReport Then rc.ColumnSolverConvergenceReport = reporter.ToString()
                    Throw New Exception(L10n.T("Could not converge to a valid solution. Please check the column specs"))
                End If
            Next

            IObj?.Paragraphs.Add("The algorithm converged in " & ic & " iterations.")

            IObj?.Paragraphs.Add("<h2>Results</h2>")

            IObj?.Paragraphs.Add(String.Format("Final converged values for T: {0}", Tj.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Final converged values for V: {0}", Vj.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Final converged values for L: {0}", Lj.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Final converged values for VSS: {0}", VSSj.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Final converged values for LSS: {0}", LSSj.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Final converged values for y: {0}", yc.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Final converged values for x: {0}", xc.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Final converged values for K: {0}", K.ToMathArrayString))
            IObj?.Paragraphs.Add(String.Format("Final converged values for Q: {0}", Q.ToMathArrayString))

            IObj?.Close()

            reporter?.AppendLine("========================================================")
            reporter?.AppendLine("Error Function Progression")
            reporter?.AppendLine("========================================================")
            reporter?.AppendLine()

            reporter?.AppendLine(String.Format("{0,-16}{1,26}{2,26}", "Iteration", "Temperature Error", "Vapor Flow Error"))
            For i = 0 To t_error_hist.Count - 1
                reporter?.AppendLine(String.Format("{0,-16}{1,26:G6}{2,26:G6}", i + 1, t_error_hist(i), vf_error_hist(i)))
            Next

            reporter?.AppendLine()
            reporter?.AppendLine("Last Updated on " + Date.Now.ToString())

            If rc.CreateSolverConvergengeReport Then rc.ColumnSolverConvergenceReport = reporter.ToString()

            'finished, return arrays

            Return New Object() {Tj, Vj, Lj, VSSj, LSSj, yc, xc, K, Q, ic, t_error}

        End Function

        Public Overrides Function SolveColumn(input As ColumnSolverInputData) As ColumnSolverOutputData

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Dim nc = input.NumberOfCompounds
            Dim ns = input.NumberOfStages
            Dim maxits = input.MaximumIterations
            Dim tol = input.Tolerances.ToArray()
            Dim F = input.FeedFlows.ToArray()
            Dim V = input.VaporFlows.ToArray()
            Dim L = input.LiquidFlows.ToArray()
            Dim VSS = input.VaporSideDraws.ToArray()
            Dim LSS = input.LiquidSideDraws.ToArray()
            Dim Kval = input.Kvalues.ToArray()
            Dim Q = input.StageHeats.ToArray()
            Dim x = input.LiquidCompositions.ToArray()
            Dim y = input.VaporCompositions.ToArray()
            Dim z = input.OverallCompositions.ToArray()
            Dim fc = input.FeedCompositions.ToArray()
            Dim HF = input.FeedEnthalpies.ToArray()
            Dim T = input.StageTemperatures.ToArray()
            Dim P = input.StagePressures.ToArray()
            Dim eff = input.StageEfficiencies.ToArray()

            Dim L1trials = input.L1trials
            Dim L2trials = input.L2trials
            Dim x1trials = input.x1trials
            Dim x2trials = input.x2trials

            Dim col = input.ColumnObject

            Dim llextractor As Boolean = False
            Dim myabs As AbsorptionColumn = TryCast(col, AbsorptionColumn)
            If myabs IsNot Nothing Then
                If CType(col, AbsorptionColumn).OperationMode = AbsorptionColumn.OpMode.Absorber Then
                    llextractor = False
                Else
                    llextractor = True
                End If
            End If

            _subcoolingdeltat = input.SubcoolingDeltaT

            Dim result As Object() = Solve(col, nc, ns, maxits, tol, F, V, Q, L, VSS, LSS, Kval, x, y, z, fc, HF, T, P,
                               input.CondenserType, -1, eff, input.ColumnType, col.PropertyPackage, col.Specs, False, False,
                               If(input.ComponentEfficiencies Is Nothing, Nothing, input.ComponentEfficiencies.ToArray()))

            Dim output As New ColumnSolverOutputData

            'Return New Object() {Tj, Vj, Lj, VSSj, LSSj, yc, xc, K, Q, ic, t_error}

            T = result(0)
            V = result(1)
            L = result(2)
            VSS = result(3)
            LSS = result(4)
            y = result(5)
            x = result(6)
            Kval = result(7)
            Q = result(8)

            Dim spci1 = col.Specs("C").ComponentIndex
            Dim spci2 = col.Specs("R").ComponentIndex

            Select Case col.Specs("C").SType
                Case ColumnSpec.SpecType.Component_Fraction
                    If col.CondenserType <> Column.condtype.Full_Reflux Then
                        If col.Specs("C").SpecUnit = "M" Or col.Specs("C").SpecUnit = "Molar" Then
                            col.Specs("C").CalculatedValue = x(0)(spci1)
                        Else 'W
                            col.Specs("C").CalculatedValue = col.PropertyPackage.AUX_CONVERT_MOL_TO_MASS(x(0))(spci1)
                        End If
                    Else
                        If col.Specs("C").SpecUnit = "M" Or col.Specs("C").SpecUnit = "Molar" Then
                            col.Specs("C").CalculatedValue = y(0)(spci1)
                        Else 'W
                            col.Specs("C").CalculatedValue = col.PropertyPackage.AUX_CONVERT_MOL_TO_MASS(y(0))(spci1)
                        End If
                    End If
                Case ColumnSpec.SpecType.Component_Mass_Flow_Rate
                    If col.CondenserType <> Column.condtype.Full_Reflux Then
                        col.Specs("C").CalculatedValue = LSS(0) * x(0)(spci1) * col.PropertyPackage.RET_VMM()(spci1) / 1000
                    Else
                        col.Specs("C").CalculatedValue = V(0) * y(0)(spci1) * col.PropertyPackage.RET_VMM()(spci1) / 1000
                    End If
                Case ColumnSpec.SpecType.Component_Molar_Flow_Rate
                    If col.CondenserType <> Column.condtype.Full_Reflux Then
                        col.Specs("C").CalculatedValue = LSS(0) * x(0)(spci1)
                    Else
                        col.Specs("C").CalculatedValue = V(0) * y(0)(spci1)
                    End If
                Case ColumnSpec.SpecType.Component_Recovery
                    Dim sumc As Double = 0
                    For j = 0 To ns
                        sumc += z(j)(spci1) * F(j)
                    Next
                    If col.CondenserType <> Column.condtype.Full_Reflux Then
                        col.Specs("C").CalculatedValue = LSS(0) * x(0)(spci1) / sumc * 100
                    Else
                        col.Specs("C").CalculatedValue = V(0) * y(0)(spci1) / sumc * 100
                    End If
                Case ColumnSpec.SpecType.Temperature
                    col.Specs("C").CalculatedValue = T(0)
                Case ColumnSpec.SpecType.Stream_Ratio
                    col.Specs("C").CalculatedValue = L(0) / LSS(0)
                Case ColumnSpec.SpecType.Product_Mass_Flow_Rate
                    col.Specs("C").CalculatedValue = LSS(0) * DirectCast(col.PropertyPackage, PropertyPackages.PropertyPackage).AUX_MMM(x(0)) / 1000
                Case ColumnSpec.SpecType.Product_Molar_Flow_Rate
                    col.Specs("C").CalculatedValue = LSS(0)
                Case ColumnSpec.SpecType.Heat_Duty
                    col.Specs("C").CalculatedValue = Math.Abs(Q(0)) * If(col.Specs("C").SpecValue < 0.0, -1.0, 1.0)
                Case ColumnSpec.SpecType.Feed_Recovery
                    col.Specs("C").CalculatedValue = LSS(0) / F.SumY * 100.0
            End Select

            Select Case col.Specs("R").SType
                Case ColumnSpec.SpecType.Component_Fraction
                    If col.Specs("R").SpecUnit = "M" Or col.Specs("R").SpecUnit = "Molar" Then
                        col.Specs("R").CalculatedValue = x(ns)(spci2)
                    Else 'W
                        col.Specs("R").CalculatedValue = col.PropertyPackage.AUX_CONVERT_MOL_TO_MASS(x(ns))(spci2)
                    End If
                Case ColumnSpec.SpecType.Component_Mass_Flow_Rate
                    col.Specs("R").CalculatedValue = L(ns) * x(ns)(spci2) * col.PropertyPackage.RET_VMM()(spci2) / 1000
                Case ColumnSpec.SpecType.Component_Molar_Flow_Rate
                    col.Specs("R").CalculatedValue = L(ns) * x(ns)(spci2)
                Case ColumnSpec.SpecType.Component_Recovery
                    Dim sumc As Double = 0
                    For j = 0 To ns
                        sumc += z(j)(spci2) * F(j)
                    Next
                    col.Specs("R").CalculatedValue = L(ns) * x(ns)(spci2) / sumc * 100
                Case ColumnSpec.SpecType.Temperature
                    col.Specs("R").CalculatedValue = T(ns)
                Case ColumnSpec.SpecType.Stream_Ratio
                    col.Specs("R").CalculatedValue = V(ns) / L(ns)
                Case ColumnSpec.SpecType.Product_Mass_Flow_Rate
                    col.Specs("R").CalculatedValue = L(ns) * DirectCast(col.PropertyPackage, PropertyPackages.PropertyPackage).AUX_MMM(x(ns)) / 1000
                Case ColumnSpec.SpecType.Product_Molar_Flow_Rate
                    col.Specs("R").CalculatedValue = L(ns)
                Case ColumnSpec.SpecType.Heat_Duty
                    col.Specs("R").CalculatedValue = Math.Abs(Q(ns)) * If(col.Specs("R").SpecValue < 0.0, -1.0, 1.0) 'the solvers keep their own sign for Q; report it as the spec was given
                Case ColumnSpec.SpecType.Feed_Recovery
                    col.Specs("R").CalculatedValue = L(ns) / F.SumY * 100.0
            End Select

            With output
                .FinalError = result(10)
                .IterationsTaken = result(9)
                .StageTemperatures = DirectCast(result(0), Double()).ToList()
                .VaporFlows = DirectCast(result(1), Double()).ToList()
                .LiquidFlows = DirectCast(result(2), Double()).ToList()
                .VaporSideDraws = DirectCast(result(3), Double()).ToList()
                .LiquidSideDraws = DirectCast(result(4), Double()).ToList()
                .VaporCompositions = DirectCast(result(5), Double()()).ToList()
                .LiquidCompositions = DirectCast(result(6), Double()()).ToList()
                .Kvalues = DirectCast(result(7), Double()()).ToList()
                .StageHeats = DirectCast(result(8), Double()).ToList()
            End With

            Return output

        End Function

    End Class

End Namespace
