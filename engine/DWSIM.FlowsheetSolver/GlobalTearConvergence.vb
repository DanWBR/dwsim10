Imports DWSIM.Interfaces
Imports DWSIM.Interfaces.Enums
Imports DWSIM.Localization

''' <summary>
''' Converges the tear streams of every recycle set to one flowsheet-level method - Global Broyden, Global
''' Anderson or Automatic - as one system: after each pass of the flowsheet it gathers each such recycle's tear vector (the
''' outlet state it ran with in <see cref="IRecycle.Values"/>, outlet minus inlet in <see cref="IRecycle.Errors"/>,
''' over temperature, pressure, enthalpy and each compound's mass flow), takes one step for all of them together,
''' and writes the new states back through <see cref="IRecycle.SetOutletStreamProperties"/>.
''' <para>
''' The variables are scaled before the step - temperature, pressure and enthalpy by their own size, each
''' recycle's compound flows by its total flow - because the two methods compare them with each other: Broyden's
''' first matrix is the identity, which is plain substitution only when the variables are of one size, and
''' Anderson's fit would otherwise be decided by the pressure in pascal alone. Unscaled, a tear stream at 5 bar
''' and 0.01 kg/s spans seven orders of magnitude.
''' </para>
''' </summary>
Public Class GlobalTearConvergence

    Private ReadOnly m_method As AccelMethod
    Private m_keys As List(Of String) = Nothing
    Private m_scale As Double() = Nothing

    ' Broyden's state: the inverse Jacobian estimate and the previous point and function
    Private m_hess As Double(,) = Nothing
    Private m_xb As Double() = Nothing
    Private m_fb As Double() = Nothing
    Private m_steps As Integer = 0

    ' Anderson's state
    Private ReadOnly m_anderson As New MathOps.MathEx.Anderson()

    ' Automatic: the method in use, the best residual so far and the steps since it last improved
    Private m_phase As AccelMethod
    Private m_best As Double = Double.MaxValue
    Private m_sinceBest As Integer = 0
    Private m_broydenSteps As Integer = 0
    Private m_x0 As Double() = Nothing     ' the scaled tear state of the first step, where Broyden starts from
    Private m_restart As Boolean = False

    ''' <summary>
    ''' Automatic's switch: when the scaled residual has not come 1 % below its best for this many steps, Anderson is
    ''' given up for Broyden. Measured on the two flowsheets of the DWSIM test corpus that Global Anderson could not
    ''' solve and Global Broyden could: on BTX Anderson fell into an exact cycle of seven steps (its history restarts
    ''' each time the residual rises, and the same path follows), on C3MR it sat on one residual for 80 steps; ten
    ''' steps catch both, and no flowsheet that Anderson solved went ten steps without a new best.
    ''' </summary>
    Public Const StallSteps As Integer = 10

    ''' <summary>For Automatic, the step at which it gave Anderson up for Broyden; -1 while it has not.</summary>
    Public ReadOnly Property SwitchedAtStep As Integer = -1

    ''' <summary>The damping of Global Broyden's step, as the solver has always applied it.</summary>
    Public Const BroydenDamping As Double = 0.7

    Public Sub New(method As AccelMethod)
        If method <> AccelMethod.GlobalBroyden AndAlso method <> AccelMethod.GlobalAnderson AndAlso method <> AccelMethod.Automatic Then
            Throw New ArgumentException(L10n.T("not a flowsheet-level method: {0}", method.ToString()))
        End If
        m_method = method
        m_phase = If(method = AccelMethod.Automatic, AccelMethod.GlobalAnderson, method)
    End Sub

    ''' <summary>
    ''' One step over every recycle in <paramref name="recycles"/> set to this object's method, after a pass of the
    ''' flowsheet. Does nothing when there is none.
    ''' </summary>
    Public Sub [Step](fbag As IFlowsheet, recycles As IEnumerable(Of String))

        Dim mine = recycles.Select(Function(r) DirectCast(fbag.SimulationObjects(r), IRecycle)).
                            Where(Function(r) r.AccelerationMethod = m_method AndAlso r.Values.Count > 0).ToList()
        If mine.Count = 0 Then Exit Sub

        ' the vector, in the order the recycles fill their dictionaries
        Dim keys As New List(Of String)
        Dim x As New List(Of Double), e As New List(Of Double), scale As New List(Of Double)
        For Each rec In mine
            Dim flowtotal As Double = 0.0
            For Each kvp In rec.Values
                If Not IsStateKey(kvp.Key) Then flowtotal += Math.Abs(kvp.Value)
            Next
            For Each kvp In rec.Values
                keys.Add(DirectCast(rec, ISimulationObject).Name & "|" & kvp.Key)
                x.Add(kvp.Value)
                e.Add(rec.Errors(kvp.Key))
                scale.Add(If(IsStateKey(kvp.Key), Math.Max(Math.Abs(kvp.Value), 1.0), Math.Max(flowtotal, 0.000000000001)))
            Next
        Next

        ' a new set of variables - the first step, or a recycle that changed - starts the method afresh. The scale is
        ' kept for the whole solve: rescaling a tear stream that started empty, each time its flow grew tenfold, threw
        ' Broyden's matrix away every decade and took 111 passes instead of 35 on a hydrogen loop
        If m_keys Is Nothing OrElse Not m_keys.SequenceEqual(keys) Then
            m_keys = keys
            m_scale = scale.ToArray()
            Dim nv As Integer = keys.Count
            m_hess = New Double(nv - 1, nv - 1) {}
            For i As Integer = 0 To nv - 1
                m_hess(i, i) = 1.0
            Next
            m_xb = New Double(nv - 1) {}
            m_fb = New Double(nv - 1) {}
            m_steps = 0
            m_broydenSteps = 0
            m_anderson.Reset()
            m_best = Double.MaxValue
            m_sinceBest = 0
            m_x0 = Nothing
        End If

        Dim n As Integer = keys.Count
        Dim xs(n - 1) As Double, fs(n - 1) As Double
        For i As Integer = 0 To n - 1
            xs(i) = x(i) / m_scale(i)
            fs(i) = e(i) / m_scale(i)
        Next

        Dim norm As Double = 0.0
        For i As Integer = 0 To n - 1
            norm += fs(i) * fs(i)
        Next
        norm = Math.Sqrt(norm)

        ' Automatic starts with Anderson, the fastest on most flowsheets, and turns to Broyden, which converged every
        ' flowsheet any method did, when Anderson stops making progress (see StallSteps)
        If m_x0 Is Nothing Then m_x0 = DirectCast(xs.Clone(), Double())
        If m_method = AccelMethod.Automatic AndAlso m_phase = AccelMethod.GlobalAnderson Then
            If norm < 0.99 * m_best Then
                m_best = norm
                m_sinceBest = 0
            Else
                m_sinceBest += 1
                If m_sinceBest >= StallSteps Then
                    m_phase = AccelMethod.GlobalBroyden
                    _SwitchedAtStep = m_steps
                    m_restart = True
                    m_broydenSteps = 0
                    ' Broyden starts over from the starting state, and the recycles' iteration counts start over with
                    ' it: counted on from Anderson's passes, a flowsheet that Global Broyden alone solves in 35-40 passes
                    ' would reach the default limit of 50 under Automatic
                    For Each rec In mine
                        Dim counter = rec.GetType().GetProperty("IterationCount")
                        If counter IsNot Nothing AndAlso counter.CanWrite Then counter.SetValue(rec, 0)
                    Next
                    For i As Integer = 0 To n - 1
                        For j As Integer = 0 To n - 1
                            m_hess(i, j) = If(i = j, 1.0, 0.0)
                        Next
                    Next
                    fbag.ShowMessage(String.Format(Globalization.CultureInfo.InvariantCulture,
                        "Automatic recycle convergence: Anderson made no progress in {0} steps (best scaled error {1:G3}); " &
                        "restarting the recycles from their starting state with Broyden at step {2}.",
                        StallSteps, m_best, m_steps), IFlowsheet.MessageType.Information)
                End If
            End If
        End If

        Dim xnew(n - 1) As Double
        If m_restart Then
            ' Broyden starts from the tear state the solve started from, as Global Broyden on its own would: the
            ' outlets get that state back, and the next pass gives its residual. Measured on the two flowsheets that
            ' need the switch: from the point where Anderson stalled Broyden solved BTX (132 calculations) and
            ' diverged on C3MR; from the best point Anderson had reached it ran out of time on both; from the start
            ' it solved both (BTX 180, C3MR 1833) - what Global Broyden alone does, after Anderson's steps.
            m_restart = False
            xnew = DirectCast(m_x0.Clone(), Double())
            GoTo writeback
        End If
        Select Case m_phase
            Case AccelMethod.GlobalBroyden
                ' broydn returns the step P to add to the point, for the residual F = x - g(x)
                Dim p(n - 1) As Double
                MathOps.MathEx.Broyden.broydn(n - 1, xs, fs, p, m_xb, m_fb, m_hess, If(m_broydenSteps = 0, 0, 1))
                m_broydenSteps += 1
                For i As Integer = 0 To n - 1
                    xnew(i) = xs(i) + BroydenDamping * p(i)
                Next
            Case AccelMethod.GlobalAnderson
                Dim gs(n - 1) As Double
                For i As Integer = 0 To n - 1
                    gs(i) = xs(i) - fs(i)
                Next
                Dim nxt = m_anderson.NextPoint(xs, gs)
                xnew = If(nxt, gs)
        End Select
writeback:
        m_steps += 1

        ' back to each recycle; a value that is not a number, or a negative temperature, pressure or flow, takes
        ' the inlet's value (plain substitution for that variable)
        Dim k As Integer = 0
        For Each rec In mine
            For Each key In rec.Values.Keys.ToList()
                Dim v As Double = xnew(k) * m_scale(k)
                Dim inlet As Double = x(k) - e(k)
                If Double.IsNaN(v) OrElse Double.IsInfinity(v) Then v = inlet
                If key <> "Enthalpy" AndAlso v < 0.0 Then v = If(IsStateKey(key), inlet, 0.0)
                rec.Values(key) = v
                k += 1
            Next
            rec.SetOutletStreamProperties()
        Next

    End Sub

    Private Shared Function IsStateKey(key As String) As Boolean
        Return key = "Temperature" OrElse key = "Pressure" OrElse key = "Enthalpy"
    End Function

End Class
