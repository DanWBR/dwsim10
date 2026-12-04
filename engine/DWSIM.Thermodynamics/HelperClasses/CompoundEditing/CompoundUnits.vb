Imports DWSIM.Interfaces

Namespace CompoundEditing

    ''' <summary>
    ''' Unit conversions between database origins. The property packages read most equation coefficients
    ''' of a ChemSep (or KDB) record and of a User compound in the same units, except the liquid density:
    ''' a ChemSep equation gives kmol/m3 and DWSIM multiplies it by the molar weight, while a User
    ''' equation gives kg/m3 directly. A tool that stamps a database record as "User" (the classic
    ''' Compound Creator does it on every save) must first rescale the liquid density coefficients, or the
    ''' compound ends up with a density about MW times too low.
    ''' </summary>
    Public Module CompoundUnits

        ''' <summary>
        ''' True if the compound comes from a database whose coefficients are read as a User compound's are,
        ''' except the liquid density, which is in kmol/m3.
        ''' </summary>
        Public Function ReadsLikeUserExceptLiquidDensity(cp As ICompoundConstantProperties) As Boolean
            Dim origin = If(cp.OriginalDB, "")
            Return origin = "ChemSep" OrElse origin = "KDB"
        End Function

        ''' <summary>
        ''' Rescales the liquid density equation of a ChemSep or KDB record from kmol/m3 to kg/m3 and marks
        ''' the compound as a User compound, so that it gives the same density as before. Returns False and
        ''' leaves the compound unchanged when it has another origin or an equation form that can't be rescaled.
        ''' </summary>
        Public Function ConvertToUserOrigin(cp As ICompoundConstantProperties) As Boolean

            If Not ReadsLikeUserExceptLiquidDensity(cp) Then Return False

            Dim eq = If(cp.LiquidDensityEquation, "").Trim()
            If eq <> "" AndAlso eq <> "0" AndAlso Not cp.IsIon AndAlso Not cp.IsSalt Then
                If Not ScaleLiquidDensity(cp, eq, cp.Molar_Weight) Then Return False
            End If

            cp.OriginalDB = "User"
            cp.CurrentDB = "User"
            Return True

        End Function

        ''' <summary>Multiplies the result of the liquid density equation by k, by changing its coefficients.</summary>
        Private Function ScaleLiquidDensity(cp As ICompoundConstantProperties, eq As String, k As Double) As Boolean

            If k <= 0.0 OrElse Double.IsNaN(k) OrElse Double.IsInfinity(k) Then Return False

            Dim eqno As Integer
            ' a user-written expression can carry its own units ("... where T in K and rho in ..."), so it
            ' can't be rescaled by wrapping it
            If Not Integer.TryParse(eq, eqno) Then Return False

            Dim lnk = Math.Log(k)
            With cp
                Select Case eqno
                    Case 1, 2, 3, 4, 5, 6, 100, 104, 116
                        ' linear in every coefficient
                        .Liquid_Density_Const_A *= k
                        .Liquid_Density_Const_B *= k
                        .Liquid_Density_Const_C *= k
                        .Liquid_Density_Const_D *= k
                        .Liquid_Density_Const_E *= k
                    Case 102, 105, 106, 211
                        ' A multiplies the whole expression
                        .Liquid_Density_Const_A *= k
                    Case 103
                        ' A + B exp(...)
                        .Liquid_Density_Const_A *= k
                        .Liquid_Density_Const_B *= k
                    Case 10, 11, 12, 13, 14, 15, 101, 115, 207
                        ' exp(A + ...)
                        .Liquid_Density_Const_A += lnk
                    Case 119
                        ' exp(A/T + B + ...)
                        .Liquid_Density_Const_B += lnk
                    Case 208, 210
                        ' 10^(A + ...)
                        .Liquid_Density_Const_A += Math.Log10(k)
                    Case 16
                        ' A + exp(B/T + C + ...)
                        .Liquid_Density_Const_A *= k
                        .Liquid_Density_Const_C += lnk
                    Case 17
                        ' A + exp(B + C T + ...)
                        .Liquid_Density_Const_A *= k
                        .Liquid_Density_Const_B += lnk
                    Case Else
                        Return False
                End Select
            End With

            Return True

        End Function

    End Module

End Namespace
