Namespace MathEx

    ''' <summary>
    ''' Anderson acceleration of a fixed-point iteration x = g(x), type II (Walker and Ni, SIAM J. Numer. Anal. 49
    ''' (2011) 1715, doi:10.1137/10078356X; Fang and Saad, Numer. Linear Algebra Appl. 16 (2009) 197,
    ''' doi:10.1002/nla.617). Each call takes the point x the map was evaluated at and what it returned, g(x), and
    ''' gives the next point: with the residual f = g(x) - x and the differences dF and dG of the last m calls,
    ''' gamma minimises |f - dF gamma| and the next point is x - dX gamma + beta (f - dF gamma), dX = dG - dF.
    ''' With beta = 1 that is g(x) - dG gamma. The variables must be scaled by the caller to comparable sizes.
    ''' The history restarts when the residual grows, which is when it no longer describes the map - in a
    ''' flowsheet, another loop moved the inlet, or the step overshot.
    ''' </summary>
    Public Class Anderson

        Private ReadOnly g_hist As New List(Of Double())
        Private ReadOnly f_hist As New List(Of Double())

        ''' <summary>How many past calls are combined (m, 1 to 20).</summary>
        Public Property Depth As Integer = 5

        ''' <summary>Damping of the step (beta, above 0 and up to 1; 1 is the undamped step).</summary>
        Public Property Beta As Double = 1.0

        ''' <summary>Forgets every call so far: the next one starts a new history.</summary>
        Public Sub Reset()
            g_hist.Clear()
            f_hist.Clear()
        End Sub

        ''' <summary>
        ''' The next point from the point <paramref name="x"/> and the map's value there, <paramref name="gx"/>
        ''' (both scaled). Nothing when there is no history to extrapolate from yet - the caller then takes
        ''' g(x), plain substitution - or when the fit cannot be solved, which also restarts the history.
        ''' </summary>
        Public Function NextPoint(x As Double(), gx As Double()) As Double()

            Dim n As Integer = x.Length
            If gx.Length <> n Then Throw New ArgumentException("x and g(x) differ in length")

            If g_hist.Count > 0 AndAlso g_hist(0).Length <> n Then Reset()

            Dim f As Double() = New Double(n - 1) {}
            For i As Integer = 0 To n - 1
                f(i) = gx(i) - x(i)
                If Not Valid(f(i)) OrElse Not Valid(gx(i)) Then
                    Reset()
                    Return Nothing
                End If
            Next

            If f_hist.Count > 0 AndAlso SquaredNorm(f) > SquaredNorm(f_hist(f_hist.Count - 1)) Then Reset()

            g_hist.Add(DirectCast(gx.Clone(), Double()))
            f_hist.Add(f)
            Dim m As Integer = Math.Min(Math.Max(Depth, 1), 20)
            While g_hist.Count > m + 1
                g_hist.RemoveAt(0)
                f_hist.RemoveAt(0)
            End While

            Dim mk As Integer = g_hist.Count - 1
            If mk < 1 Then Return Nothing

            ' the differences between consecutive calls, column j from call j to call j + 1
            Dim dF(mk - 1)() As Double, dG(mk - 1)() As Double
            For j As Integer = 0 To mk - 1
                dF(j) = New Double(n - 1) {}
                dG(j) = New Double(n - 1) {}
                For i As Integer = 0 To n - 1
                    dF(j)(i) = f_hist(j + 1)(i) - f_hist(j)(i)
                    dG(j)(i) = g_hist(j + 1)(i) - g_hist(j)(i)
                Next
            Next

            ' normal equations of the least-squares fit, with a slight Tikhonov term so that two calls that
            ' barely differ do not make the system singular
            Dim A(mk - 1, mk - 1) As Double, b(mk - 1) As Double
            Dim diagmax As Double = 0.0
            For j As Integer = 0 To mk - 1
                For k As Integer = 0 To mk - 1
                    Dim s As Double = 0.0
                    For i As Integer = 0 To n - 1
                        s += dF(j)(i) * dF(k)(i)
                    Next
                    A(j, k) = s
                Next
                Dim sb As Double = 0.0
                For i As Integer = 0 To n - 1
                    sb += dF(j)(i) * f(i)
                Next
                b(j) = sb
                diagmax = Math.Max(diagmax, A(j, j))
            Next
            If Not diagmax > 0.0 Then
                ' the residual did not move: nothing to extrapolate from, start again from this call
                g_hist.RemoveRange(0, mk)
                f_hist.RemoveRange(0, mk)
                Return Nothing
            End If
            For j As Integer = 0 To mk - 1
                A(j, j) += 0.0000000001 * diagmax
            Next

            Dim gamma As Double() = SolveSmall(A, b, mk)
            If gamma Is Nothing Then
                g_hist.RemoveRange(0, mk)
                f_hist.RemoveRange(0, mk)
                Return Nothing
            End If

            Dim bt As Double = If(Beta > 0.0 AndAlso Beta <= 1.0, Beta, 1.0)
            Dim xnew As Double() = New Double(n - 1) {}
            For i As Integer = 0 To n - 1
                Dim dFg As Double = 0.0, dGg As Double = 0.0
                For j As Integer = 0 To mk - 1
                    dFg += dF(j)(i) * gamma(j)
                    dGg += dG(j)(i) * gamma(j)
                Next
                xnew(i) = x(i) - (dGg - dFg) + bt * (f(i) - dFg)
                If Not Valid(xnew(i)) Then
                    Reset()
                    Return Nothing
                End If
            Next

            Return xnew

        End Function

        Private Shared Function Valid(v As Double) As Boolean
            Return Not Double.IsNaN(v) AndAlso Not Double.IsInfinity(v)
        End Function

        Private Shared Function SquaredNorm(v As Double()) As Double
            Dim s As Double = 0.0
            For Each e In v
                s += e * e
            Next
            Return s
        End Function

        ''' <summary>Gaussian elimination with partial pivoting of a small dense system; Nothing when it is singular.</summary>
        Private Shared Function SolveSmall(A As Double(,), b As Double(), n As Integer) As Double()

            Dim M(n - 1, n - 1) As Double, r(n - 1) As Double
            For i As Integer = 0 To n - 1
                For j As Integer = 0 To n - 1
                    M(i, j) = A(i, j)
                Next
                r(i) = b(i)
            Next

            For k As Integer = 0 To n - 1
                Dim p As Integer = k
                For i As Integer = k + 1 To n - 1
                    If Math.Abs(M(i, k)) > Math.Abs(M(p, k)) Then p = i
                Next
                If Not Math.Abs(M(p, k)) > 0.0 Then Return Nothing
                If p <> k Then
                    For j As Integer = 0 To n - 1
                        Dim t As Double = M(k, j) : M(k, j) = M(p, j) : M(p, j) = t
                    Next
                    Dim tr As Double = r(k) : r(k) = r(p) : r(p) = tr
                End If
                For i As Integer = k + 1 To n - 1
                    Dim fct As Double = M(i, k) / M(k, k)
                    For j As Integer = k To n - 1
                        M(i, j) -= fct * M(k, j)
                    Next
                    r(i) -= fct * r(k)
                Next
            Next

            Dim xs(n - 1) As Double
            For i As Integer = n - 1 To 0 Step -1
                Dim s As Double = r(i)
                For j As Integer = i + 1 To n - 1
                    s -= M(i, j) * xs(j)
                Next
                xs(i) = s / M(i, i)
                If Not Valid(xs(i)) Then Return Nothing
            Next
            Return xs

        End Function

    End Class

End Namespace
