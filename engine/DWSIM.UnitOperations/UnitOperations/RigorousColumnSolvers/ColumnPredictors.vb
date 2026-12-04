'    Initial estimates for rigorous columns predicted from the columns' own converged solutions.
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

Imports System.Linq
Imports DWSIM.UnitOperations.UnitOperations
Imports DWSIM.UnitOperations.UnitOperations.Auxiliary.SepOps

Namespace UnitOperations.Auxiliary.SepOps.Predictors

    ''' <summary>
    ''' Settings of the column predictors. They are process-wide: the history and the bank they fill are a state of the
    ''' session, not of a flowsheet, and are never saved.
    ''' </summary>
    Public NotInheritable Class ColumnPredictorSettings

        ''' <summary>
        ''' Store every converged column solution of a flowsheet in which some column uses a predictor, whatever provider the
        ''' column that converged uses, so that the bank forms by itself. A flowsheet with no predictor stores nothing.
        ''' </summary>
        Public Shared Property EnablePassiveCollection As Boolean = True
        ''' <summary>
        ''' The most solutions kept in all the banks together, and the most columns with a history; past them the oldest
        ''' go first. A solution of a 100-stage column with 30 compounds takes about 50 kB.
        ''' </summary>
        Public Shared Property MaxStoredSolutions As Integer = 2000
        ''' <summary>The most columns whose history (for P1) is kept; past it the one solved longest ago is forgotten.</summary>
        Public Shared Property MaxColumnsWithHistory As Integer = 200
        ''' <summary>P1 applies only when the new input lies within this cosine of the direction of the last change.</summary>
        Public Shared Property SecantMinCosine As Double = 0.9
        ''' <summary>P1 never extrapolates further than this many times the last step.</summary>
        Public Shared Property SecantMaxAlpha As Double = 2.0
        ''' <summary>P1 extrapolates flows in log scale, so that none goes negative.</summary>
        Public Shared Property SecantUseLogFlows As Boolean = True
        ''' <summary>Converged solutions kept per column and structure for P1.</summary>
        Public Shared Property HistorySize As Integer = 5
        ''' <summary>Neighbours combined by P2 (1: the nearest alone).</summary>
        Public Shared Property NNk As Integer = 1
        ''' <summary>P2 gives nothing when its nearest neighbour is further than this, in scaled inputs.</summary>
        Public Shared Property NNMaxDistance As Double = 0.5
        ''' <summary>Solutions kept per structure in the bank; the oldest goes first.</summary>
        Public Shared Property BankMaxEntriesPerKey As Integer = 200
        ''' <summary>A predicted stage temperature is kept within the history's range widened by this, K.</summary>
        Public Shared Property TemperatureClipMargin As Double = 30.0
        ''' <summary>Write the predictor used for every column solve to the flowsheet's log.</summary>
        Public Shared Property DiagnosticsLogging As Boolean = False
        ''' <summary>
        ''' A column whose loop tolerance is above this is always started from the default estimates. With a loose
        ''' tolerance a column stops wherever its start puts it, and the default start is the only one that repeats:
        ''' the extractive distillation sample, its Wang-Henke column at 20 inside the solvent recycle, took 515 % longer
        ''' over a 13-point feed sweep on the chain (and on DWSIM's own "update the estimates"), with products up to
        ''' 26 % off; at 1e-4 the same sweep took 9 % less and matched. DWSIM's columns are saved at 1e-5 as a rule.
        ''' </summary>
        Public Shared Property MaxColumnTolerance As Double = 0.01

        ''' <summary>The names the providers are registered under in <see cref="Column.ExternalInitialEstimatesProviders"/>.</summary>
        Public Const SecantName As String = "Predictor: Secant (continuation)"
        Public Const NearestName As String = "Predictor: Nearest Neighbor"
        Public Const ChainedName As String = "Predictor: Secant + NN (chained)"

    End Class

    ''' <summary>
    ''' A column's converged solution as the predictors keep it: the inputs that defined the problem (<see cref="U"/>, raw)
    ''' and the profiles that solved it (<see cref="S"/>).
    ''' </summary>
    Public Class ColumnSolutionEntry
        Public Property U As Double()
        Public Property S As ColumnState
        Public Property Iterations As Integer
        Public Property Method As String = ""
        Public Property Stamp As Date = Date.Now
    End Class

    ''' <summary>A column's profiles: stage temperatures (K), liquid and vapour flows (mol/s), compositions and side draws.</summary>
    Public Class ColumnState
        Public Property T As Double()
        Public Property L As Double()
        Public Property V As Double()
        Public Property X As Double()()
        Public Property Y As Double()()
        Public Property LSS As Double()
        Public Property VSS As Double()

        Public Function Clone() As ColumnState
            Return New ColumnState With {
                .T = CType(T.Clone(), Double()), .L = CType(L.Clone(), Double()), .V = CType(V.Clone(), Double()),
                .X = X.Select(Function(r) CType(r.Clone(), Double())).ToArray(),
                .Y = Y.Select(Function(r) CType(r.Clone(), Double())).ToArray(),
                .LSS = CType(LSS.Clone(), Double()), .VSS = CType(VSS.Clone(), Double())}
        End Function
    End Class

    ''' <summary>What the last prediction for a column was, for the log and the benchmark.</summary>
    Public Class ColumnPredictionInfo
        ''' <summary>"P1", "P2", "last solution" or "default".</summary>
        Public Property Source As String = "default"
        Public Property Alpha As Double = Double.NaN
        Public Property Cosine As Double = Double.NaN
        Public Property Distance As Double = Double.NaN
        ''' <summary>Why a predictor gave nothing, when it did not.</summary>
        Public Property Note As String = ""
    End Class

    ''' <summary>
    ''' The predictors (P1, the secant continuation, and P2, the nearest neighbour), the history and the bank they read,
    ''' and the clean-up every predicted estimate goes through. A predictor only proposes the starting profiles: the
    ''' column solver still solves the MESH equations, and a column that fails from a prediction is solved again from
    ''' the default estimates (<see cref="Column.Calculate"/>).
    ''' </summary>
    Public NotInheritable Class ColumnPredictors

        Private Shared ReadOnly Gate As New Object
        Private Shared ReadOnly History As New Dictionary(Of String, List(Of ColumnSolutionEntry))
        Private Shared ReadOnly Bank As New Dictionary(Of String, List(Of ColumnSolutionEntry))
        Private Shared ReadOnly Scales As New Dictionary(Of String, Double())
        Private Shared ReadOnly LastInfo As New Dictionary(Of String, ColumnPredictionInfo)

        Private Sub New()
        End Sub

        ''' <summary>The solutions kept in the banks and the columns with a history.</summary>
        Public Shared Function StoredCounts() As (Solutions As Integer, ColumnsWithHistory As Integer)
            SyncLock Gate
                Return (Bank.Values.Sum(Function(l) l.Count), History.Count)
            End SyncLock
        End Function

        ''' <summary>Forgets every history, bank and scale (a benchmark starts each configuration from nothing).</summary>
        Public Shared Sub Clear()
            SyncLock Gate
                History.Clear()
                Bank.Clear()
                Scales.Clear()
                LastInfo.Clear()
            End SyncLock
        End Sub

        ''' <summary>How a column's last estimates were made; Nothing before its first solve with a predictor.</summary>
        Public Shared Function GetLastPrediction(column As Column) As ColumnPredictionInfo
            SyncLock Gate
                Dim info As ColumnPredictionInfo = Nothing
                LastInfo.TryGetValue(ColumnId(column), info)
                Return info
            End SyncLock
        End Function

        ' an identity for each flowsheet instance: clones of one flowsheet solved in parallel carry the same names and tags
        Private Shared ReadOnly FlowsheetIds As New System.Runtime.CompilerServices.ConditionalWeakTable(Of Object, String)

        Private Shared Function ColumnId(column As Column) As String
            Dim fsid As String = ""
            If column.FlowSheet IsNot Nothing Then fsid = FlowsheetIds.GetValue(column.FlowSheet, Function(f) Guid.NewGuid().ToString("N"))
            Return fsid & "|" & If(column.Name, "") & "|" & If(column.GraphicObject IsNot Nothing, column.GraphicObject.Tag, "")
        End Function

        ' ---------------------------------------------------------------- the problem: structure and inputs

        ''' <summary>
        ''' Identifies the problems that can be compared: column type, condenser, reboiled or refluxed absorber, the
        ''' number of stages, the compounds in order, the property package, the stages that take feeds, side draws and
        ''' fixed duties, and the types and units of the two specifications (not their values). Solutions of different
        ''' keys are never mixed.
        ''' </summary>
        Public Shared Function StructureKey(column As Column, input As ColumnSolverInputData) As String
            Dim parts As New List(Of String)
            parts.Add(column.GetType().Name)
            parts.Add(input.ColumnType.ToString())
            parts.Add(input.CondenserType.ToString())
            Dim dc = TryCast(column, DistillationColumn)
            If dc IsNot Nothing Then parts.Add(If(dc.ReboiledAbsorber, "reboiled", "") & If(dc.RefluxedAbsorber, "refluxed", ""))
            parts.Add("ns=" & input.NumberOfStages.ToString())
            If column.FlowSheet IsNot Nothing Then parts.Add("c=" & String.Join(",", column.FlowSheet.SelectedCompounds.Keys))
            If column.PropertyPackage IsNot Nothing Then parts.Add("pp=" & column.PropertyPackage.ComponentName & "/" & column.PropertyPackage.Tag)
            parts.Add("feeds=" & String.Join(",", StagesWith(input.FeedFlows)))
            parts.Add("lss=" & String.Join(",", StagesWith(input.LiquidSideDraws, skipFirst:=True)))
            parts.Add("vss=" & String.Join(",", StagesWith(input.VaporSideDraws, skipFirst:=True)))
            parts.Add("q=" & String.Join(",", StagesWith(input.StageHeats)))
            parts.Add("cs=" & SpecKey(input.CondenserSpec))
            parts.Add("rs=" & SpecKey(input.ReboilerSpec))
            Return String.Join(";", parts)
        End Function

        Private Shared Function SpecKey(spec As ColumnSpec) As String
            If spec Is Nothing Then Return "-"
            Return spec.SType.ToString() & "[" & spec.SpecUnit & "]" & If(spec.ComponentID, "")
        End Function

        Private Shared Function StagesWith(values As List(Of Double), Optional skipFirst As Boolean = False) As IEnumerable(Of Integer)
            If values Is Nothing Then Return New Integer() {}
            Return Enumerable.Range(0, values.Count).Where(Function(i) (Not skipFirst OrElse i > 0) AndAlso Math.Abs(values(i)) > 0.0)
        End Function

        ''' <summary>
        ''' The inputs that define the problem, raw: for every feed stage its molar flow, enthalpy and composition, the top
        ''' and bottom pressures, the two specification values (in their own units, which are part of the key), the fixed
        ''' stage duties and the side draw rates.
        ''' </summary>
        Public Shared Function InputVector(input As ColumnSolverInputData) As Double()
            Return InputVectorWithKinds(input).U
        End Function

        ''' <summary>
        ''' The inputs and the kind of each - F a flow, H an enthalpy, X a mole fraction, P a pressure, S a specification
        ''' value, Q a stage duty - which sets its scale (<see cref="ScaleFor"/>).
        ''' </summary>
        Public Shared Function InputVectorWithKinds(input As ColumnSolverInputData) As (U As Double(), Kinds As Char())
            Dim u As New List(Of Double), k As New List(Of Char)
            Dim add = Sub(v As Double, kind As Char)
                          u.Add(v) : k.Add(kind)
                      End Sub
            For Each i In StagesWith(input.FeedFlows)
                add(input.FeedFlows(i), "F"c)
                add(input.FeedEnthalpies(i), "H"c)
                For Each z In input.FeedCompositions(i) : add(z, "X"c) : Next
            Next
            add(input.StagePressures(0), "P"c)
            add(input.StagePressures(input.NumberOfStages), "P"c)
            If input.CondenserSpec IsNot Nothing Then add(input.CondenserSpec.SpecValue, "S"c)
            If input.ReboilerSpec IsNot Nothing Then add(input.ReboilerSpec.SpecValue, "S"c)
            For Each i In StagesWith(input.StageHeats) : add(input.StageHeats(i), "Q"c) : Next
            For Each i In StagesWith(input.LiquidSideDraws, skipFirst:=True) : add(input.LiquidSideDraws(i), "F"c) : Next
            For Each i In StagesWith(input.VaporSideDraws, skipFirst:=True) : add(input.VaporSideDraws(i), "F"c) : Next
            Return (u.ToArray(), k.ToArray())
        End Function

        ''' <summary>
        ''' The scale of every input of a key, set by the first solution stored under it and by the input's kind: every
        ''' flow by the total feed flow, a mole fraction by itself but at least 0.01 (a trace that doubles is not a new
        ''' problem), a pressure by itself but at least 1 kPa, an enthalpy, a duty and a specification value by
        ''' themselves but at least 1 and 1e-6. One vector holds pascals and moles per second: scaled together, the
        ''' pressure decided every distance (P2 found a feed four times larger 0.23 away).
        ''' </summary>
        Private Shared Function ScaleFor(key As String, u As Double(), kinds As Char()) As Double()
            Dim s As Double() = Nothing
            If Scales.TryGetValue(key, s) AndAlso s.Length = u.Length Then Return s
            Dim feed As Double = Enumerable.Range(0, u.Length).Where(Function(i) kinds(i) = "F"c).Sum(Function(i) Math.Abs(u(i)))
            s = Enumerable.Range(0, u.Length).Select(Function(i)
                                                         Select Case kinds(i)
                                                             Case "F"c : Return Math.Max(feed, 0.000000001)
                                                             Case "X"c : Return Math.Max(Math.Abs(u(i)), 0.01)
                                                             Case "P"c : Return Math.Max(Math.Abs(u(i)), 1000.0)
                                                             Case "S"c : Return Math.Max(Math.Abs(u(i)), 0.000001)
                                                             Case Else : Return Math.Max(Math.Abs(u(i)), 1.0)
                                                         End Select
                                                     End Function).ToArray()
            Scales(key) = s
            Return s
        End Function

        Private Shared Function Scaled(u As Double(), scale As Double()) As Double()
            Return Enumerable.Range(0, u.Length).Select(Function(i) u(i) / scale(i)).ToArray()
        End Function

        ' ---------------------------------------------------------------- collection

        ''' <summary>
        ''' Stores a converged solution: in the column's history (P1) and in the bank of its structure (P2). Called by the
        ''' column after it converged, with the input it was solved from and its final profiles.
        ''' </summary>
        Public Shared Sub Record(column As Column, input As ColumnSolverInputData, state As ColumnState, iterations As Integer, method As String)
            If Not ColumnPredictorSettings.EnablePassiveCollection Then Exit Sub
            If Not PredictorInUse(column) Then Exit Sub
            If Not IsValidState(state) Then Exit Sub
            Dim key = StructureKey(column, input)
            Dim uk = InputVectorWithKinds(input)
            Dim entry As New ColumnSolutionEntry With {.U = uk.U, .S = state.Clone(), .Iterations = iterations, .Method = method}
            SyncLock Gate
                Dim scale = ScaleFor(key, uk.U, uk.Kinds)
                Dim hkey = ColumnId(column) & "#" & key
                Dim h As List(Of ColumnSolutionEntry) = Nothing
                If Not History.TryGetValue(hkey, h) Then h = New List(Of ColumnSolutionEntry) : History(hkey) = h
                ' the same input solved again replaces its entry: two equal inputs in a row leave P1 no direction
                If h.Count > 0 AndAlso h(h.Count - 1).U.Length = uk.U.Length AndAlso
                    Norm(Enumerable.Range(0, uk.U.Length).Select(Function(i) (uk.U(i) - h(h.Count - 1).U(i)) / scale(i)).ToArray()) <= 0.000000000001 Then
                    h.RemoveAt(h.Count - 1)
                End If
                h.Add(entry)
                While h.Count > Math.Max(ColumnPredictorSettings.HistorySize, 2) : h.RemoveAt(0) : End While
                Dim b As List(Of ColumnSolutionEntry) = Nothing
                If Not Bank.TryGetValue(key, b) Then b = New List(Of ColumnSolutionEntry) : Bank(key) = b
                b.Add(entry)
                While b.Count > Math.Max(ColumnPredictorSettings.BankMaxEntriesPerKey, 1) : b.RemoveAt(0) : End While
                Trim()
            End SyncLock
        End Sub

        ''' <summary>True when the column, or another column of its flowsheet, starts from one of the predictors.</summary>
        Private Shared Function PredictorInUse(column As Column) As Boolean
            If IsPredictor(column.InitialEstimatesProvider) Then Return True
            Dim fs = column.FlowSheet
            If fs Is Nothing Then Return False
            Try
                Return fs.SimulationObjects.Values.OfType(Of Column).Any(Function(c) IsPredictor(c.InitialEstimatesProvider))
            Catch ex As InvalidOperationException
                ' the flowsheet's objects changed while being read: count it as in use, as the column is being solved
                Return True
            End Try
        End Function

        ''' <summary>Holds the banks and the histories to their caps, the oldest out first (called under the lock).</summary>
        Private Shared Sub Trim()
            Dim total As Integer = Bank.Values.Sum(Function(l) l.Count)
            While total > Math.Max(ColumnPredictorSettings.MaxStoredSolutions, 1)
                Dim oldest = Bank.Where(Function(kv) kv.Value.Count > 0).OrderBy(Function(kv) kv.Value(0).Stamp).First()
                oldest.Value.RemoveAt(0)
                If oldest.Value.Count = 0 Then
                    Bank.Remove(oldest.Key)
                    Scales.Remove(oldest.Key)
                End If
                total -= 1
            End While
            While History.Count > Math.Max(ColumnPredictorSettings.MaxColumnsWithHistory, 1)
                Dim stale = History.OrderBy(Function(kv) If(kv.Value.Count > 0, kv.Value(kv.Value.Count - 1).Stamp, Date.MinValue)).First().Key
                History.Remove(stale)
            End While
        End Sub

        ''' <summary>Copies a column's final profiles (<c>Tf</c>, <c>Lf</c>, <c>Vf</c>, <c>xf</c>, <c>yf</c>, <c>LSSf</c>, <c>VSSf</c>).</summary>
        Public Shared Function StateFromColumn(column As Column) As ColumnState
            Return New ColumnState With {
                .T = CType(column.Tf.Clone(), Double()), .L = CType(column.Lf.Clone(), Double()), .V = CType(column.Vf.Clone(), Double()),
                .X = column.xf.Cast(Of Double()).Select(Function(r) CType(r.Clone(), Double())).ToArray(),
                .Y = column.yf.Cast(Of Double()).Select(Function(r) CType(r.Clone(), Double())).ToArray(),
                .LSS = CType(column.LSSf.Clone(), Double()), .VSS = CType(column.VSSf.Clone(), Double())}
        End Function

        ' ---------------------------------------------------------------- P1, the secant continuation

        ''' <summary>
        ''' P1: with the column's two last solutions (u1, s1) and (u2, s2) of this structure and the new input u3,
        ''' s3 = s2 + alpha (s2 - s1), alpha the projection of u3 - u2 on d = u2 - u1. It applies when the new input lies
        ''' within <see cref="ColumnPredictorSettings.SecantMinCosine"/> of d and 0 &lt; alpha &lt;= SecantMaxAlpha; when
        ''' u3 is u2, it gives s2. Nothing otherwise, with the reason in <paramref name="info"/>.
        ''' </summary>
        Public Shared Function PredictSecant(column As Column, input As ColumnSolverInputData, info As ColumnPredictionInfo) As ColumnState
            Dim key = StructureKey(column, input)
            Dim uk = InputVectorWithKinds(input)
            Dim u3raw = uk.U
            Dim e1, e2 As ColumnSolutionEntry
            Dim scale As Double()
            SyncLock Gate
                Dim h As List(Of ColumnSolutionEntry) = Nothing
                If Not History.TryGetValue(ColumnId(column) & "#" & key, h) OrElse h.Count = 0 Then info.Note = "P1: no solution of this structure yet" : Return Nothing
                scale = ScaleFor(key, u3raw, uk.Kinds)
                e2 = h(h.Count - 1)
                e1 = If(h.Count >= 2, h(h.Count - 2), Nothing)
            End SyncLock
            If e2.U.Length <> u3raw.Length Then info.Note = "P1: inputs differ in length" : Return Nothing

            Dim u2 = Scaled(e2.U, scale), u3 = Scaled(u3raw, scale)
            Dim step3 = Enumerable.Range(0, u3.Length).Select(Function(i) u3(i) - u2(i)).ToArray()
            Dim n3 = Norm(step3)
            If n3 <= 0.000000000001 Then
                info.Alpha = 0.0 : info.Cosine = 1.0
                Return e2.S.Clone()
            End If
            If e1 Is Nothing Then info.Note = "P1: one solution only" : Return Nothing

            Dim u1 = Scaled(e1.U, scale)
            Dim d = Enumerable.Range(0, u2.Length).Select(Function(i) u2(i) - u1(i)).ToArray()
            Dim nd = Norm(d)
            If nd <= 0.000000000001 Then info.Note = "P1: the last two inputs are the same" : Return Nothing
            Dim dot As Double = Enumerable.Range(0, d.Length).Sum(Function(i) step3(i) * d(i))
            info.Alpha = dot / (nd * nd)
            info.Cosine = dot / (n3 * nd)
            If info.Cosine < ColumnPredictorSettings.SecantMinCosine Then info.Note = "P1: the input moved in another direction" : Return Nothing
            If info.Alpha <= 0.0 OrElse info.Alpha > ColumnPredictorSettings.SecantMaxAlpha Then info.Note = "P1: the step is outside (0, alpha max]" : Return Nothing

            Return Extrapolate(e1.S, e2.S, info.Alpha)
        End Function

        ''' <summary>s2 + alpha (s2 - s1); flows in log scale when <see cref="ColumnPredictorSettings.SecantUseLogFlows"/>.</summary>
        Public Shared Function Extrapolate(s1 As ColumnState, s2 As ColumnState, alpha As Double) As ColumnState
            Dim lin = Function(a As Double(), b As Double()) Enumerable.Range(0, b.Length).Select(Function(i) b(i) + alpha * (b(i) - a(i))).ToArray()
            Dim flows = Function(a As Double(), b As Double())
                            If Not ColumnPredictorSettings.SecantUseLogFlows Then Return lin(a, b)
                            Return Enumerable.Range(0, b.Length).Select(Function(i)
                                                                            If a(i) > 0.0 AndAlso b(i) > 0.0 Then Return b(i) * Math.Pow(b(i) / a(i), alpha)
                                                                            Return b(i) + alpha * (b(i) - a(i))
                                                                        End Function).ToArray()
                        End Function
            Return New ColumnState With {
                .T = lin(s1.T, s2.T), .L = flows(s1.L, s2.L), .V = flows(s1.V, s2.V),
                .X = Enumerable.Range(0, s2.X.Length).Select(Function(i) lin(s1.X(i), s2.X(i))).ToArray(),
                .Y = Enumerable.Range(0, s2.Y.Length).Select(Function(i) lin(s1.Y(i), s2.Y(i))).ToArray(),
                .LSS = flows(s1.LSS, s2.LSS), .VSS = flows(s1.VSS, s2.VSS)}
        End Function

        ' ---------------------------------------------------------------- P2, the nearest neighbour

        ''' <summary>
        ''' P2: the stored solution of this structure whose scaled inputs are nearest the new ones (k = 1), or the
        ''' inverse-distance average of the k nearest. Nothing when the bank has none or the nearest is further than
        ''' <see cref="ColumnPredictorSettings.NNMaxDistance"/>.
        ''' </summary>
        Public Shared Function PredictNearest(column As Column, input As ColumnSolverInputData, info As ColumnPredictionInfo) As ColumnState
            Dim key = StructureKey(column, input)
            Dim uk = InputVectorWithKinds(input)
            Dim u3raw = uk.U
            Dim entries As List(Of ColumnSolutionEntry)
            Dim scale As Double()
            SyncLock Gate
                Dim b As List(Of ColumnSolutionEntry) = Nothing
                If Not Bank.TryGetValue(key, b) OrElse b.Count = 0 Then info.Note = "P2: the bank has no solution of this structure" : Return Nothing
                entries = b.Where(Function(e) e.U.Length = u3raw.Length).ToList()
                scale = ScaleFor(key, u3raw, uk.Kinds)
            End SyncLock
            If entries.Count = 0 Then info.Note = "P2: no stored solution has these inputs" : Return Nothing

            Dim u3 = Scaled(u3raw, scale)
            Dim ranked = entries.Select(Function(e)
                                            Dim ue = Scaled(e.U, scale)
                                            Return New With {.E = e, .D = Norm(Enumerable.Range(0, u3.Length).Select(Function(i) u3(i) - ue(i)).ToArray())}
                                        End Function).OrderBy(Function(p) p.D).ToList()
            info.Distance = ranked(0).D
            If ranked(0).D > ColumnPredictorSettings.NNMaxDistance Then info.Note = "P2: the nearest solution is too far" : Return Nothing

            Dim k = Math.Max(1, Math.Min(ColumnPredictorSettings.NNk, ranked.Count))
            If k = 1 Then Return ranked(0).E.S.Clone()
            Dim near = ranked.Take(k).Where(Function(p) p.D <= ColumnPredictorSettings.NNMaxDistance).ToList()
            Dim w = near.Select(Function(p) 1.0 / (p.D + 0.000000001)).ToArray()
            Dim sw = w.Sum()
            Dim avg = Function(pick As Func(Of ColumnState, Double())) As Double()
                          Dim n = pick(near(0).E.S).Length
                          Return Enumerable.Range(0, n).Select(Function(i) Enumerable.Range(0, near.Count).Sum(Function(j) w(j) * pick(near(j).E.S)(i)) / sw).ToArray()
                      End Function
            Dim s0 = near(0).E.S
            Return New ColumnState With {
                .T = avg(Function(s) s.T), .L = avg(Function(s) s.L), .V = avg(Function(s) s.V),
                .X = Enumerable.Range(0, s0.X.Length).Select(Function(r) avg(Function(s) s.X(r))).ToArray(),
                .Y = Enumerable.Range(0, s0.Y.Length).Select(Function(r) avg(Function(s) s.Y(r))).ToArray(),
                .LSS = avg(Function(s) s.LSS), .VSS = avg(Function(s) s.VSS)}
        End Function

        ''' <summary>The column's last solution of this structure, whatever its input (the third link of the chain).</summary>
        Public Shared Function LastSolution(column As Column, input As ColumnSolverInputData) As ColumnState
            Dim key = StructureKey(column, input)
            SyncLock Gate
                Dim h As List(Of ColumnSolutionEntry) = Nothing
                If History.TryGetValue(ColumnId(column) & "#" & key, h) AndAlso h.Count > 0 Then Return h(h.Count - 1).S.Clone()
            End SyncLock
            Return Nothing
        End Function

        ' ---------------------------------------------------------------- applying a prediction

        ''' <summary>
        ''' Cleans a predicted state up: compositions clipped to [1e-20, 1] and normalised on every stage, flows to at least
        ''' 1e-10 mol/s, temperatures to the range of the history of this structure widened by
        ''' <see cref="ColumnPredictorSettings.TemperatureClipMargin"/>. False when a value is not a number or the profiles
        ''' do not match the column's stages and compounds: the prediction is then dropped.
        ''' </summary>
        Public Shared Function Sanitize(state As ColumnState, ns As Integer, nc As Integer, tmin As Double, tmax As Double) As Boolean
            If state Is Nothing Then Return False
            If state.T Is Nothing OrElse state.T.Length <> ns + 1 OrElse state.L.Length <> ns + 1 OrElse state.V.Length <> ns + 1 Then Return False
            If state.X.Length <> ns + 1 OrElse state.Y.Length <> ns + 1 Then Return False
            For Each arr In {state.T, state.L, state.V, state.LSS, state.VSS}
                If arr Is Nothing OrElse arr.Any(Function(v) Double.IsNaN(v) OrElse Double.IsInfinity(v)) Then Return False
            Next
            For i = 0 To ns
                If state.X(i).Length <> nc OrElse state.Y(i).Length <> nc Then Return False
                If Not NormaliseRow(state.X(i)) OrElse Not NormaliseRow(state.Y(i)) Then Return False
                state.L(i) = Math.Max(state.L(i), 0.0000000001)
                state.V(i) = Math.Max(state.V(i), 0.0000000001)
                If Not Double.IsNaN(tmin) AndAlso Not Double.IsNaN(tmax) Then
                    state.T(i) = Math.Min(Math.Max(state.T(i), tmin - ColumnPredictorSettings.TemperatureClipMargin), tmax + ColumnPredictorSettings.TemperatureClipMargin)
                End If
                If state.T(i) <= 0.0 Then Return False
            Next
            For i = 0 To state.LSS.Length - 1 : state.LSS(i) = Math.Max(state.LSS(i), 0.0) : Next
            For i = 0 To state.VSS.Length - 1 : state.VSS(i) = Math.Max(state.VSS(i), 0.0) : Next
            Return True
        End Function

        Private Shared Function NormaliseRow(row As Double()) As Boolean
            For j = 0 To row.Length - 1
                If Double.IsNaN(row(j)) OrElse Double.IsInfinity(row(j)) Then Return False
                row(j) = Math.Min(Math.Max(row(j), 1.0E-20), 1.0)
            Next
            Dim sum = row.Sum()
            If Not sum > 0.0 Then Return False
            For j = 0 To row.Length - 1 : row(j) /= sum : Next
            Return True
        End Function

        ''' <summary>The temperature range of the stored solutions of this structure (NaN, NaN when there is none).</summary>
        Public Shared Function TemperatureRange(column As Column, input As ColumnSolverInputData) As (Min As Double, Max As Double)
            Dim key = StructureKey(column, input)
            SyncLock Gate
                Dim pool As New List(Of ColumnSolutionEntry)
                Dim b As List(Of ColumnSolutionEntry) = Nothing
                If Bank.TryGetValue(key, b) Then pool.AddRange(b)
                Dim h As List(Of ColumnSolutionEntry) = Nothing
                If History.TryGetValue(ColumnId(column) & "#" & key, h) Then pool.AddRange(h)
                If pool.Count = 0 Then Return (Double.NaN, Double.NaN)
                Return (pool.Min(Function(e) e.S.T.Min()), pool.Max(Function(e) e.S.T.Max()))
            End SyncLock
        End Function

        ''' <summary>
        ''' Puts a predicted state into the default input: the stage temperatures, flows, compositions, K-values (y / x) and
        ''' the side draws when they are of the same shape. Everything else - specifications, feeds, pressures,
        ''' efficiencies - stays as the column set it.
        ''' </summary>
        Public Shared Sub Apply(state As ColumnState, input As ColumnSolverInputData)
            Dim ns = input.NumberOfStages
            input.StageTemperatures = state.T.ToList()
            input.LiquidFlows = state.L.ToList()
            input.VaporFlows = state.V.ToList()
            input.LiquidCompositions = state.X.Select(Function(r) CType(r.Clone(), Double())).ToList()
            input.VaporCompositions = state.Y.Select(Function(r) CType(r.Clone(), Double())).ToList()
            input.Kvalues = Enumerable.Range(0, ns + 1).Select(Function(i) Enumerable.Range(0, state.X(i).Length).Select(Function(j) state.Y(i)(j) / Math.Max(state.X(i)(j), 1.0E-20)).ToArray()).ToList()
            ' a side draw that is specified keeps its value; only a profile of the same shape is taken
            If state.LSS.Length = input.LiquidSideDraws.Count AndAlso input.LiquidSideDraws.All(Function(v) v = 0.0) Then input.LiquidSideDraws = state.LSS.ToList()
            If state.VSS.Length = input.VaporSideDraws.Count AndAlso input.VaporSideDraws.All(Function(v) v = 0.0) Then input.VaporSideDraws = state.VSS.ToList()
        End Sub

        ''' <summary>
        ''' The estimates a predictor provider gives: the column's default input, with the profiles of the first link of
        ''' <paramref name="links"/> that predicts (after <see cref="Sanitize"/>). The default input alone when none does.
        ''' </summary>
        Friend Shared Function Estimate(column As Column, links As String()) As ColumnSolverInputData
            Dim input = column.GetSolverInputData()
            Dim info As New ColumnPredictionInfo()
            Dim notes As New List(Of String)
            If column.ExternalLoopTolerance > ColumnPredictorSettings.MaxColumnTolerance OrElse
                column.InternalLoopTolerance > ColumnPredictorSettings.MaxColumnTolerance Then
                ' no warm start on a loose column (see MaxColumnTolerance): links left empty, the default input stays
                notes.Add(String.Format(Globalization.CultureInfo.InvariantCulture, "the column's tolerance ({0:G3}) is above {1:G3}: default estimates",
                                        Math.Max(column.ExternalLoopTolerance, column.InternalLoopTolerance), ColumnPredictorSettings.MaxColumnTolerance))
                links = New String() {}
            End If
            Dim absorber = TryCast(column, AbsorptionColumn)
            If absorber IsNot Nothing AndAlso absorber.OperationMode = AbsorptionColumn.OpMode.Extractor Then
                ' a liquid-liquid extractor starts from its own trials of two liquids, which replace the flows, compositions
                ' and K-values of any estimate: a predicted temperature profile left beside them made a mixed start that
                ' took 5 times the iterations on DWSIM's liquid-liquid extraction sample
                notes.Add("a liquid-liquid extractor starts from its own trials: default estimates")
                links = New String() {}
            End If
            Dim range = TemperatureRange(column, input)
            For Each link In links
                Dim s As ColumnState = Nothing
                Dim attempt As New ColumnPredictionInfo()
                Select Case link
                    Case "P1" : s = PredictSecant(column, input, attempt)
                    Case "P2" : s = PredictNearest(column, input, attempt)
                    Case "last solution" : s = LastSolution(column, input)
                End Select
                If s IsNot Nothing AndAlso Sanitize(s, input.NumberOfStages, input.NumberOfCompounds, range.Min, range.Max) Then
                    Apply(s, input)
                    attempt.Source = link
                    info = attempt
                    Exit For
                End If
                If attempt.Note <> "" Then notes.Add(attempt.Note)
                If s IsNot Nothing Then notes.Add(link & ": the prediction did not survive the clean-up")
                If link = "P1" Then info.Alpha = attempt.Alpha : info.Cosine = attempt.Cosine
                If link = "P2" Then info.Distance = attempt.Distance
            Next
            If info.Source = "default" Then info.Note = String.Join("; ", notes)
            SyncLock Gate
                LastInfo(ColumnId(column)) = info
            End SyncLock
            If ColumnPredictorSettings.DiagnosticsLogging AndAlso column.FlowSheet IsNot Nothing Then
                column.FlowSheet.ShowMessage(String.Format(Globalization.CultureInfo.InvariantCulture,
                    "{0}: initial estimates from {1} (alpha {2:G3}, cosine {3:G3}, distance {4:G3}){5}",
                    If(column.GraphicObject IsNot Nothing, column.GraphicObject.Tag, column.Name), info.Source,
                    info.Alpha, info.Cosine, info.Distance, If(info.Note <> "", " - " & info.Note, "")),
                    Interfaces.IFlowsheet.MessageType.Information)
            End If
            Return input
        End Function

        Private Shared Function IsValidState(s As ColumnState) As Boolean
            If s Is Nothing OrElse s.T Is Nothing OrElse s.T.Length = 0 Then Return False
            Dim bad = Function(a As Double()) a Is Nothing OrElse a.Any(Function(v) Double.IsNaN(v) OrElse Double.IsInfinity(v))
            Return Not (bad(s.T) OrElse bad(s.L) OrElse bad(s.V) OrElse bad(s.LSS) OrElse bad(s.VSS) OrElse
                        s.X.Any(Function(r) bad(r)) OrElse s.Y.Any(Function(r) bad(r)))
        End Function

        Private Shared Function Norm(v As Double()) As Double
            Return Math.Sqrt(v.Sum(Function(x) x * x))
        End Function

        ''' <summary>True for the provider names of these predictors (the column falls back to the default estimates when one fails).</summary>
        Public Shared Function IsPredictor(provider As String) As Boolean
            Return provider = ColumnPredictorSettings.SecantName OrElse provider = ColumnPredictorSettings.NearestName OrElse
                   provider = ColumnPredictorSettings.ChainedName
        End Function

    End Class

    ''' <summary>P1 alone: the secant continuation from the column's last two solutions, or the default estimates.</summary>
    Public Class SecantInitialEstimatesProvider
        Implements IExternalColumnInitialEstimatesProvider
        Public Function GetInitialEstimates(column As Column) As ColumnSolverInputData Implements IExternalColumnInitialEstimatesProvider.GetInitialEstimates
            Return ColumnPredictors.Estimate(column, {"P1"})
        End Function
    End Class

    ''' <summary>P2 alone: the nearest stored solution of the same structure, or the default estimates.</summary>
    Public Class NearestNeighborInitialEstimatesProvider
        Implements IExternalColumnInitialEstimatesProvider
        Public Function GetInitialEstimates(column As Column) As ColumnSolverInputData Implements IExternalColumnInitialEstimatesProvider.GetInitialEstimates
            Return ColumnPredictors.Estimate(column, {"P2"})
        End Function
    End Class

    ''' <summary>The chain: P1, then P2, then the column's last solution, then the default estimates.</summary>
    Public Class ChainedInitialEstimatesProvider
        Implements IExternalColumnInitialEstimatesProvider
        Public Function GetInitialEstimates(column As Column) As ColumnSolverInputData Implements IExternalColumnInitialEstimatesProvider.GetInitialEstimates
            Return ColumnPredictors.Estimate(column, {"P1", "P2", "last solution"})
        End Function
    End Class

End Namespace
