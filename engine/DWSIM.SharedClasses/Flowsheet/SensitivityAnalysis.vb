'    Sensitivity Analysis Classes
'    Copyright 2009-2014 Daniel Wagner O. de Medeiros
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

Imports System.Xml
Imports System.IO
Imports System.Runtime.Serialization.Formatters.Binary
Imports System.Runtime.Serialization
Imports System.Linq

''' <summary>
''' Contains classes for defining and running sensitivity analyses and optimization studies on DWSIM flowsheets.
''' </summary>
Namespace Flowsheet.Optimization

    <System.Serializable()> Public Class SensitivityAnalysisCase

        Implements ICloneable, Interfaces.ICustomXMLSerialization

        Public iv1 As New SAVariable
        Public iv2 As New SAVariable
        Public dv As New SAVariable

        Public name As String = ""
        Public description As String = ""
        ''' <summary>
        ''' The points of the last run, which are saved with the case. Each one is a Double() with the first
        ''' independent variable, the second one (zero when the case has one variable) and then the dependent
        ''' variables in the order of <see cref="depvariables"/>, or the value of the expression. The values
        ''' of the variables are in SI units.
        ''' </summary>
        <Xml.Serialization.XmlIgnore()> Public results As ArrayList
        Public stats As String = ""
        Public numvar As Integer = 1

        Public depvartype As SADependentVariableType = SADependentVariableType.Variable

        Public expression As String = ""
        <System.NonSerialized()> Public exbase As CompiledExpression
        <System.NonSerialized()> Public econtext As ExpressionEvaluator.VariableTable

        Public variables As New Dictionary(Of String, SAVariable)
        Public depvariables As New Dictionary(Of String, SAVariable)

        Sub New()
            iv1 = New SAVariable
            iv2 = New SAVariable
            dv = New SAVariable
            variables = New Dictionary(Of String, SAVariable)
            depvariables = New Dictionary(Of String, SAVariable)
            results = New ArrayList()
        End Sub

        Public Function Clone() As Object Implements System.ICloneable.Clone

            Dim copy As New SensitivityAnalysisCase()
            copy.LoadData(SaveData())

            Return copy

        End Function

        Public Function LoadData(data As System.Collections.Generic.List(Of System.Xml.Linq.XElement)) As Boolean Implements Interfaces.ICustomXMLSerialization.LoadData

            XMLSerializer.XMLSerializer.Deserialize(Me, data, True)

            Dim xel As XElement = (From xel2 As XElement In data Select xel2 Where xel2.Name = "IV1").SingleOrDefault
            iv1.LoadData(xel.Elements.ToList)
            xel = (From xel2 As XElement In data Select xel2 Where xel2.Name = "IV2").SingleOrDefault
            iv2.LoadData(xel.Elements.ToList)
            xel = (From xel2 As XElement In data Select xel2 Where xel2.Name = "DV").SingleOrDefault
            dv.LoadData(xel.Elements.ToList)

            For Each xel0 As XElement In (From xel2 As XElement In data Select xel2 Where xel2.Name = "Variables").SingleOrDefault.Elements.ToList
                Dim savar As New SAVariable
                savar.LoadData(xel0.Elements.ToList)
                variables.Add(xel0.@Key, savar)
            Next

            For Each xel0 As XElement In (From xel2 As XElement In data Select xel2 Where xel2.Name = "DepVariables").SingleOrDefault.Elements.ToList
                Dim savar As New SAVariable
                savar.LoadData(xel0.Elements.ToList)
                depvariables.Add(xel0.@Key, savar)
            Next

            results = ResultRows.Load(data)

            Return True

        End Function

        Public Function SaveData() As System.Collections.Generic.List(Of System.Xml.Linq.XElement) Implements Interfaces.ICustomXMLSerialization.SaveData

            Dim elements As List(Of XElement) = XMLSerializer.XMLSerializer.Serialize(Me, True)

            With elements
                .Add(New XElement("IV1", iv1.SaveData.ToArray))
                .Add(New XElement("IV2", iv2.SaveData.ToArray))
                .Add(New XElement("DV", dv.SaveData.ToArray))
                .Add(New XElement("Variables"))
                For Each kvp As KeyValuePair(Of String, SAVariable) In variables
                    .Item(.Count - 1).Add(New XElement("Variable", New XAttribute("Key", kvp.Key), kvp.Value.SaveData.ToArray))
                Next
                .Add(New XElement("DepVariables"))
                For Each kvp As KeyValuePair(Of String, SAVariable) In depvariables
                    .Item(.Count - 1).Add(New XElement("Variable", New XAttribute("Key", kvp.Key), kvp.Value.SaveData.ToArray))
                Next
                .Add(ResultRows.Save(results))
            End With

            Return elements

        End Function

    End Class

    ''' <summary>Saves and loads the results of a sensitivity analysis or optimization case as rows of numbers.</summary>
    Public NotInheritable Class ResultRows

        Public Shared Function Save(results As ArrayList) As XElement

            Dim element As New XElement("Results")
            If results Is Nothing Then Return element
            Dim ci = Globalization.CultureInfo.InvariantCulture
            For Each item In results
                Dim values As New List(Of String)
                If TypeOf item Is Double() Then
                    For Each d In DirectCast(item, Double())
                        values.Add(d.ToString("R", ci))
                    Next
                Else
                    Try
                        values.Add(Convert.ToDouble(item, ci).ToString("R", ci))
                    Catch ex As Exception
                        Continue For
                    End Try
                End If
                element.Add(New XElement("Row", String.Join(";", values)))
            Next
            Return element

        End Function

        ''' <summary>The rows of a saved case. When scalar is true, each row is a Double; otherwise it is a Double().</summary>
        Public Shared Function Load(data As List(Of XElement), Optional scalar As Boolean = False) As ArrayList

            Dim results As New ArrayList()
            Dim element = data.Where(Function(x) x.Name = "Results").FirstOrDefault()
            If element Is Nothing Then Return results
            Dim ci = Globalization.CultureInfo.InvariantCulture
            For Each row In element.Elements("Row")
                Dim values As New List(Of Double)
                For Each part In row.Value.Split(";"c)
                    Dim d As Double
                    If Double.TryParse(part, Globalization.NumberStyles.Float, ci, d) Then values.Add(d) Else values.Add(Double.NaN)
                Next
                If scalar Then
                    If values.Count > 0 Then results.Add(values(0))
                Else
                    results.Add(values.ToArray())
                End If
            Next
            Return results

        End Function

    End Class

    <System.Serializable()> Public Class SAVariable

        Implements Interfaces.ICustomXMLSerialization

        Public objectID As String = ""
        Public objectTAG As String = ""
        Public propID As String = ""
        Public unit As String = ""
        Public points As Integer = 0
        Public name As String = ""
        Public id As String = ""
        Public currentvalue As Double = 0.0#
        Public lowerlimit As Nullable(Of Double)
        Public upperlimit As Nullable(Of Double)

        Sub New()
            points = 5
        End Sub

        Public Function LoadData(data As System.Collections.Generic.List(Of System.Xml.Linq.XElement)) As Boolean Implements Interfaces.ICustomXMLSerialization.LoadData
            XMLSerializer.XMLSerializer.Deserialize(Me, data, True)
            Return True
        End Function

        Public Function SaveData() As System.Collections.Generic.List(Of System.Xml.Linq.XElement) Implements Interfaces.ICustomXMLSerialization.SaveData
            Return XMLSerializer.XMLSerializer.Serialize(Me, True)
        End Function

    End Class

    Public Enum SADependentVariableType
        Variable = 0
        Expression = 1
    End Enum

End Namespace
