'    Centrifugal Pump Calculation Routines 
'    Copyright 2008-2014 Daniel Wagner O. de Medeiros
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


Imports DWSIM.Thermodynamics
Imports DWSIM.Thermodynamics.Streams
Imports DWSIM.SharedClasses
Imports DWSIM.UnitOperations.UnitOperations.Auxiliary
Imports DWSIM.Thermodynamics.BaseClasses
Imports DWSIM.Interfaces.Enums
Imports DWSIM.MathOps.MathEx.Interpolation
Imports DWSIM.Localization

''' <summary>
''' Provides auxiliary classes for pump curve and performance data used by the pump unit operation,
''' including head, efficiency, and NPSH curves.
''' </summary>
Namespace UnitOperations.Auxiliary.PumpOps

    ''' <summary>
    ''' Specifies the type of performance curve associated with a pump dataset.
    ''' </summary>
    Public Enum CurveType
        ''' <summary>Head (pressure rise) vs. flow curve.</summary>
        Head
        ''' <summary>Shaft power vs. flow curve.</summary>
        Power
        ''' <summary>Net Positive Suction Head required vs. flow curve.</summary>
        NPSHr
        ''' <summary>Pump efficiency vs. flow curve.</summary>
        Efficiency
        ''' <summary>System resistance head vs. flow curve.</summary>
        SystemHead
        ''' <summary>No curve type assigned.</summary>
        None
    End Enum

    ''' <summary>
    ''' Holds a named collection of pump performance curves (head, power, efficiency, NPSHr)
    ''' together with impeller geometry and speed data for a single operating configuration.
    ''' </summary>
    Public Class CurveSet

        Implements Interfaces.ICustomXMLSerialization

        ''' <summary>Gets or sets the display name of this curve set.</summary>
        Public Property Name As String = "MyCurveSet"

        ''' <summary>Gets or sets a human-readable description of this curve set.</summary>
        Public Property Description As String = "MyCurveSetDescription"

        ''' <summary>Gets or sets the impeller diameter used for this curve set.</summary>
        Property ImpellerDiameter As Double = 200.0

        ''' <summary>Gets or sets the impeller rotational speed (RPM) for this curve set.</summary>
        Property ImpellerSpeed As Double = 1450.0

        ''' <summary>Gets or sets the unit string for the impeller diameter value.</summary>
        Property ImpellerDiameterUnit As String = "mm"

        ''' <summary>Gets or sets the head vs. flow performance curve.</summary>
        Property CurveHead As New Curve

        ''' <summary>Gets or sets the shaft power vs. flow performance curve.</summary>
        Property CurvePower As New Curve

        ''' <summary>Gets or sets the efficiency vs. flow performance curve.</summary>
        Property CurveEfficiency As New Curve

        ''' <summary>Gets or sets the NPSHr vs. flow performance curve.</summary>
        Property CurveNPSHr As New Curve

        ''' <summary>Serializes the curve set to a list of XML elements.</summary>
        ''' <returns>A list of <see cref="XElement"/> representing the serialized curve set.</returns>
        Public Function SaveData() As List(Of XElement) Implements ICustomXMLSerialization.SaveData
            Return XMLSerializer.XMLSerializer.Serialize(Me)
        End Function

        ''' <summary>Deserializes the curve set from a list of XML elements.</summary>
        ''' <param name="data">The XML element list containing the saved curve set data.</param>
        ''' <returns><c>True</c> if deserialization succeeded.</returns>
        Public Function LoadData(data As List(Of XElement)) As Boolean Implements ICustomXMLSerialization.LoadData
            Return XMLSerializer.XMLSerializer.Deserialize(Me, data)
        End Function

    End Class

    ''' <summary>
    ''' Represents a single performance curve defined by paired X/Y data points,
    ''' a curve type, display name, and units for each axis.
    ''' </summary>
    <System.Serializable()> Public Class Curve

        Implements Interfaces.ICustomXMLSerialization

        ''' <summary>Gets or sets the X-axis (independent variable) data points of the curve.</summary>
        Public Property X As New List(Of Double)
        ''' <summary>Gets or sets the Y-axis (dependent variable) data points of the curve.</summary>
        Public Property Y As New List(Of Double)

        Protected _xunit As String = ""
        Protected _yunit As String = ""
        Protected _type As CurveType
        Protected _id As String = ""
        Protected _name As String = ""
        Protected _enabled As Boolean = False

        ''' <summary>Initializes a new <see cref="Curve"/> with full data and unit information.</summary>
        ''' <param name="id">Unique identifier for the curve.</param>
        ''' <param name="name">Display name of the curve.</param>
        ''' <param name="x">X-axis data points.</param>
        ''' <param name="xunit">Unit string for the X axis.</param>
        ''' <param name="y">Y-axis data points.</param>
        ''' <param name="yunit">Unit string for the Y axis.</param>
        ''' <param name="type">The <see cref="CurveType"/> classification of the curve.</param>
        Sub New(ByVal id As String, ByVal name As String, ByVal x As List(Of Double), ByVal xunit As String, ByVal y As List(Of Double), ByVal yunit As String, ByVal type As CurveType)
            Me.New()
            Me.ID = id
            Me.Name = name
            Me.x = x
            Me.y = y
            Me.xunit = xunit
            Me.yunit = yunit
            Me.CvType = type
        End Sub

        ''' <summary>Initializes a new <see cref="Curve"/> with an identifier, name, and type but no data points.</summary>
        ''' <param name="id">Unique identifier for the curve.</param>
        ''' <param name="name">Display name of the curve.</param>
        ''' <param name="type">The <see cref="CurveType"/> classification of the curve.</param>
        Sub New(ByVal id As String, ByVal name As String, ByVal type As CurveType)
            Me.New()
            Me.ID = id
            Me.Name = name
            Me.CvType = type
        End Sub

        ''' <summary>Initializes a new empty <see cref="Curve"/> instance.</summary>
        Sub New()
            _X = New List(Of Double)
            _Y = New List(Of Double)
        End Sub

        ''' <summary>Gets or sets a value indicating whether this curve is active and used in calculations.</summary>
        Public Property Enabled() As Boolean
            Get
                Return _enabled
            End Get
            Set(ByVal value As Boolean)
                _enabled = value
            End Set
        End Property

        ''' <summary>Gets or sets the display name of this curve.</summary>
        Public Property Name() As String
            Get
                Return _name
            End Get
            Set(ByVal value As String)
                _name = value
            End Set
        End Property

        ''' <summary>Gets or sets the unique identifier of this curve.</summary>
        Public Property ID() As String
            Get
                Return _id
            End Get
            Set(ByVal value As String)
                _id = value
            End Set
        End Property

        ''' <summary>Gets or sets the <see cref="CurveType"/> classification of this curve.</summary>
        Public Property CvType() As CurveType
            Get
                Return _type
            End Get
            Set(ByVal value As CurveType)
                _type = value
            End Set
        End Property

        ''' <summary>Gets or sets the unit string for the Y-axis values of this curve.</summary>
        Public Property yunit() As String
            Get
                Return _yunit
            End Get
            Set(ByVal value As String)
                _yunit = value
            End Set
        End Property

        ''' <summary>Gets or sets the unit string for the X-axis values of this curve.</summary>
        Public Property xunit() As String
            Get
                Return _xunit
            End Get
            Set(ByVal value As String)
                _xunit = value
            End Set
        End Property

        ''' <summary>Deserializes the curve data from a list of XML elements.</summary>
        ''' <param name="data">The XML element list containing the saved curve data.</param>
        ''' <returns><c>True</c> if deserialization succeeded.</returns>
        Public Function LoadData(data As System.Collections.Generic.List(Of System.Xml.Linq.XElement)) As Boolean Implements Interfaces.ICustomXMLSerialization.LoadData

            Try
                Dim xel As XElement = (From xmlprop In data Select xmlprop Where xmlprop.Name = "x").FirstOrDefault
                If xel IsNot Nothing Then
                    Dim val As ArrayList = XMLSerializer.XMLSerializer.StringToArray(xel.Value, System.Globalization.CultureInfo.InvariantCulture)
                    X = val.ToDoubleList()
                End If
                xel = (From xmlprop In data Select xmlprop Where xmlprop.Name = "y").FirstOrDefault
                If xel IsNot Nothing Then
                    Dim val = XMLSerializer.XMLSerializer.StringToArray(xel.Value, System.Globalization.CultureInfo.InvariantCulture)
                    Y = val.ToDoubleList()
                End If
            Catch ex As Exception
            End Try

            Return XMLSerializer.XMLSerializer.Deserialize(Me, data)

        End Function

        ''' <summary>Serializes the curve data to a list of XML elements.</summary>
        ''' <returns>A list of <see cref="System.Xml.Linq.XElement"/> representing the serialized curve.</returns>
        Public Function SaveData() As System.Collections.Generic.List(Of System.Xml.Linq.XElement) Implements Interfaces.ICustomXMLSerialization.SaveData

            Return XMLSerializer.XMLSerializer.Serialize(Me)

        End Function

    End Class

End Namespace

Namespace UnitOperations

    ''' <summary>
    ''' Represents a centrifugal (or other type) pump unit operation that increases the pressure of a
    ''' liquid stream. Supports multiple calculation modes including fixed pressure rise, fixed outlet
    ''' pressure, energy-stream-driven, power-driven, and performance-curve-based calculations.
    ''' Adiabatic efficiency and NPSH are computed alongside outlet conditions.
    ''' </summary>
    <System.Serializable()> Public Partial Class Pump

        Inherits UnitOperations.UnitOpBaseClass

        ''' <summary>Gets or sets the simulation object class category (PressureChangers).</summary>
        Public Overrides Property ObjectClass As SimulationObjectClass = SimulationObjectClass.PressureChangers

        ''' <summary>Gets a value indicating whether this unit operation supports dynamic simulation mode.</summary>
        Public Overrides ReadOnly Property SupportsDynamicMode As Boolean = True

        ''' <summary>Gets a value indicating that this unit operation has dedicated dynamic-mode properties.</summary>
        Public Overrides ReadOnly Property HasPropertiesForDynamicMode As Boolean = True

        ''' <summary>The classic (WinForms) editor window open for this pump, if any. Not saved with the flowsheet.</summary>
        <NonSerialized> <Xml.Serialization.XmlIgnore> Public f As Object

        ''' <summary>Gets the list of pump equipment sub-types available for this unit operation.</summary>
        Public Overrides ReadOnly Property EquipmentTypes As List(Of String)
            Get
                Return New List(Of String) From {"", "Centrifugal", "Diaphragm", "Gear"}
            End Get
        End Property

        ''' <summary>
        ''' Defines the available calculation modes for the pump unit operation.
        ''' </summary>
        Public Enum CalculationMode
            ''' <summary>Calculate results from a specified pressure rise (delta P).</summary>
            Delta_P = 0
            ''' <summary>Calculate results from a specified outlet pressure.</summary>
            OutletPressure = 1
            ''' <summary>Calculate results from the power supplied via a connected energy stream.</summary>
            EnergyStream = 2
            ''' <summary>Calculate results using head vs. flow performance curves.</summary>
            Curves = 3
            ''' <summary>Calculate results from a specified shaft power value.</summary>
            Power = 4
            ''' <summary>
            ''' Positive displacement machine: the flow comes from the displacement and the
            ''' speed, and the system decides the discharge pressure.
            ''' </summary>
            PositiveDisplacement = 5
        End Enum

        Protected m_dp As Nullable(Of Double)
        Protected m_dt As Nullable(Of Double)
        Protected m_DQ As Nullable(Of Double)

        Protected m_eta As Nullable(Of Double) = 75
        Protected m_npsh As Nullable(Of Double)
        Protected m_pout As Double = 0

        Protected m_ignorephase As Boolean = True

        Protected m_FixOnDeltaP As Boolean = True
        Protected m_cmode As CalculationMode = CalculationMode.Delta_P

        ''' <summary>Gets or sets the pump equipment sub-type (e.g. "Centrifugal", "Gear").</summary>
        Property PumpType As String = ""

        Protected _curvehead As Double
        Protected _curveeff As Double
        Protected _curvenpsh As Double
        Protected _curvepower As Double
        Protected _curvesyshead As Double
        Protected _curveflow As Double

        ''' <summary>Gets or sets the calculated outlet temperature of the pump (K).</summary>
        Property OutletTemperature As Double = 298.15#

        ''' <summary>Gets or sets the performance curve set used when the Curves calculation mode is active.</summary>
        Public Property PumpCurveSet As New PumpOps.CurveSet

        ''' <summary>
        ''' Gets or sets the measured curve sets of a variable-speed pump, keyed by the speed (RPM)
        ''' each one was measured at. <see cref="PumpCurveSet"/> is always one of the measured sets,
        ''' at its own <see cref="PumpOps.CurveSet.ImpellerSpeed"/>; this dictionary holds the others.
        ''' While it is empty the pump behaves exactly as a single-curve pump, covering other speeds
        ''' with the affinity laws.
        ''' </summary>
        Public Property CurveSets As New Dictionary(Of Integer, PumpOps.CurveSet)

        ''' <summary>
        ''' Gets or sets the volume the machine displaces per revolution (m3/rev), used by the
        ''' PositiveDisplacement calculation mode. The flow it delivers is this volume times
        ''' the speed times the volumetric efficiency, whatever the discharge pressure.
        ''' </summary>
        Public Property Displacement As Double = 0.0005

        ''' <summary>
        ''' Gets or sets the volumetric efficiency of a positive displacement machine (%), the
        ''' share of the swept volume that leaves through the discharge rather than slipping
        ''' back past the clearances.
        ''' </summary>
        Public Property VolumetricEfficiency As Double = 95.0

        ''' <summary>
        ''' Gets or sets the setting of the relief valve of a positive displacement machine
        ''' (Pa). A displacement pump against a closed discharge has nothing to limit its
        ''' pressure, so the relief is part of the machine. Zero leaves it unlimited.
        ''' </summary>
        Public Property ReliefPressure As Double = 0.0

        ''' <summary>Gets the volumetric flow the machine displaced on the last run (m3/s).</summary>
        Public Property DeliveredVolumetricFlow As Double = 0.0

        ''' <summary>Gets the mass flow the machine displaced on the last run (kg/s).</summary>
        Public Property DeliveredMassFlow As Double = 0.0

        ''' <summary>
        ''' Gets or sets the supply frequency (Hz) that drives the pump at the speed its reference
        ''' curves were measured at. The editors label each curve set with the frequency an inverter
        ''' would have to deliver for it, which is how a variable-frequency dataset is published.
        ''' </summary>
        Public Property NominalFrequency As Double = 60.0

        ''' <summary>
        ''' Gets or sets the rotational speed the pump is running at (RPM), used to scale the performance
        ''' curves through the affinity laws when the Curves calculation mode is active. The curves
        ''' themselves are taken to have been measured at <see cref="PumpOps.CurveSet.ImpellerSpeed"/>.
        ''' Zero means the pump runs at the speed the curves were measured at, leaving them unscaled.
        ''' </summary>
        Public Property OperatingSpeed As Double = 0.0

        ''' <summary>
        ''' Returns the speed the pump is running at (RPM), falling back to the speed the curves were
        ''' measured at when <see cref="OperatingSpeed"/> is left at zero.
        ''' </summary>
        Public ReadOnly Property EffectiveSpeed As Double
            Get
                If OperatingSpeed > 0.0 Then Return OperatingSpeed
                Return PumpCurveSet.ImpellerSpeed
            End Get
        End Property

        ''' <summary>
        ''' Returns every measured curve set, the reference one included, ordered by the speed it was
        ''' measured at. A set in <see cref="CurveSets"/> at the reference speed replaces the
        ''' reference set, so the same speed is never listed twice.
        ''' </summary>
        Public Function MeasuredCurveSets() As List(Of KeyValuePair(Of Double, PumpOps.CurveSet))

            Dim sets As New Dictionary(Of Double, PumpOps.CurveSet)

            If PumpCurveSet IsNot Nothing AndAlso PumpCurveSet.ImpellerSpeed > 0.0 Then
                sets(PumpCurveSet.ImpellerSpeed) = PumpCurveSet
            End If

            If CurveSets IsNot Nothing Then
                For Each kvp In CurveSets
                    If kvp.Value Is Nothing OrElse kvp.Key <= 0 Then Continue For
                    sets(CDbl(kvp.Key)) = kvp.Value
                Next
            End If

            If sets.Count = 0 AndAlso PumpCurveSet IsNot Nothing Then sets(PumpCurveSet.ImpellerSpeed) = PumpCurveSet

            Return sets.OrderBy(Function(kvp) kvp.Key).ToList()

        End Function

        'proxy properties

        ''' <summary>Returns the available calculation mode names and their IDs for this unit operation.</summary>
        ''' <returns>An array of strings describing each <see cref="CalculationMode"/>.</returns>
        Public Overrides Function GetCalculationModes() As String()

            Dim modes As New List(Of String)

            For Each tstEnum As CalculationMode In System.Enum.GetValues(GetType(CalculationMode))
                modes.Add(String.Format("Name: {0}  ID: {1}", tstEnum.ToString, CInt(tstEnum).ToString()))
            Next

            Return modes.ToArray()

        End Function

        ''' <summary>Sets the active calculation mode by numeric ID.</summary>
        ''' <param name="modeID">Integer identifier corresponding to a <see cref="CalculationMode"/> value.</param>
        ''' <returns>The name of the newly set calculation mode as a string.</returns>
        Public Overrides Function SetCalculationMode(modeID As Integer) As Object

            Me.CalcMode = modeID

            Return CalcMode.ToString()

        End Function

        ''' <summary>Gets or sets the adiabatic pump efficiency as a percentage (0-100).</summary>
        Public Property Efficiency As Double
            Get
                Return Eficiencia.GetValueOrDefault()
            End Get
            Set(value As Double)
                Eficiencia = value
            End Set
        End Property

        ''' <summary>Gets or sets the power consumed by the pump (kW).</summary>
        Public Property HeatDuty As Double
            Get
                Return DeltaQ.GetValueOrDefault()
            End Get
            Set(value As Double)
                DeltaQ = value
            End Set
        End Property

        ''' <summary>Gets or sets the pressure rise across the pump (Pa).</summary>
        Public Property PressureIncrease As Double
            Get
                Return DeltaP.GetValueOrDefault()
            End Get
            Set(value As Double)
                DeltaP = value
            End Set
        End Property

        ''' <summary>Gets or sets the temperature change across the pump (K).</summary>
        Public Property TemperatureChange As Double
            Get
                Return DeltaT.GetValueOrDefault()
            End Get
            Set(value As Double)
                DeltaT = value
            End Set
        End Property

        ''' <summary>Creates a deep copy of this pump object by round-tripping through XML serialization.</summary>
        ''' <returns>A new <see cref="Pump"/> instance with the same property values.</returns>
        Public Overrides Function CloneXML() As Object
            Dim obj As ICustomXMLSerialization = New Pump()
            obj.LoadData(Me.SaveData)
            Return obj
        End Function

        ''' <summary>Restores the pump's state from a list of XML elements, including legacy curve data.</summary>
        ''' <param name="data">The XML element list produced by a previous <see cref="SaveData"/> call.</param>
        ''' <returns><c>True</c> if loading succeeded.</returns>
        Public Overrides Function LoadData(data As System.Collections.Generic.List(Of System.Xml.Linq.XElement)) As Boolean

            MyBase.LoadData(data)

            For Each xel As XElement In (From xel2 As XElement In data Select xel2 Where xel2.Name = "Curves").Elements.ToList
                Dim cv As New PumpOps.Curve()
                cv.LoadData(xel.Elements.ToList)
                Select Case cv.Name
                    Case "POWER"
                        PumpCurveSet.CurvePower = cv
                    Case "EFF"
                        PumpCurveSet.CurveEfficiency = cv
                    Case "NPSH"
                        PumpCurveSet.CurveNPSHr = cv
                    Case "HEAD"
                        PumpCurveSet.CurveHead = cv
                End Select
            Next

            Dim xid = data.Where(Function(d) d.Name = "ImpellerDiameter").FirstOrDefault()
            If xid IsNot Nothing Then
                PumpCurveSet.ImpellerDiameter = xid.Value.ToDoubleFromInvariant()
            End If
            Dim xir = data.Where(Function(d) d.Name = "ImpellerSpeed").FirstOrDefault()
            If xir IsNot Nothing Then
                PumpCurveSet.ImpellerSpeed = xir.Value.ToDoubleFromInvariant()
            End If
            Dim xidu = data.Where(Function(d) d.Name = "DiameterUnit").FirstOrDefault()
            If xidu IsNot Nothing Then
                PumpCurveSet.ImpellerDiameterUnit = xidu.Value
            End If

            'the curve sets of a variable-speed pump, each one keyed by the speed it was measured at.
            'Absent from a file saved by an older version, which simply leaves the dictionary empty.
            CurveSets = New Dictionary(Of Integer, PumpOps.CurveSet)

            Dim xcs = data.Where(Function(d) d.Name = "CurveSets").FirstOrDefault()
            If xcs IsNot Nothing Then
                For Each xel As XElement In xcs.Elements.ToList
                    Dim speed As Integer
                    If xel.Attribute("RotationSpeed") Is Nothing OrElse
                       Not Integer.TryParse(xel.Attribute("RotationSpeed").Value, Globalization.NumberStyles.Integer, Globalization.CultureInfo.InvariantCulture, speed) Then
                        FlowSheet?.ShowMessage(L10n.T("{0}: a performance curve set was stored without a valid speed and was not loaded.", GraphicObject?.Tag),
                                               IFlowsheet.MessageType.Warning)
                        Continue For
                    End If
                    Dim cset As New PumpOps.CurveSet()
                    cset.LoadData(xel.Elements.ToList)
                    CurveSets(speed) = cset
                Next
            End If

            Return True

        End Function

        ''' <summary>Serializes the pump's state to a list of XML elements.</summary>
        ''' <returns>A list of <see cref="System.Xml.Linq.XElement"/> representing the serialized pump state.</returns>
        Public Overrides Function SaveData() As System.Collections.Generic.List(Of System.Xml.Linq.XElement)

            Dim elements As System.Collections.Generic.List(Of System.Xml.Linq.XElement) = MyBase.SaveData()
            Dim ci As Globalization.CultureInfo = Globalization.CultureInfo.InvariantCulture

            'the reflection serializer handles PumpCurveSet on its own, but not a dictionary of them,
            'so the sets of a variable-speed pump are written here, keyed by their measured speed.
            If CurveSets IsNot Nothing AndAlso CurveSets.Count > 0 Then
                Dim xcs As New XElement("CurveSets")
                For Each kvp In CurveSets
                    If kvp.Value Is Nothing Then Continue For
                    xcs.Add(New XElement("CurveSet", New XAttribute("RotationSpeed", kvp.Key.ToString(ci)), kvp.Value.SaveData().ToArray()))
                Next
                elements.Add(xcs)
            End If

            Return elements

        End Function

        ''' <summary>Gets or sets the volumetric flow rate at the pump's operating point on the performance curve (m3/s).</summary>
        Public Property CurveFlow() As Double
            Get
                Return _curveflow
            End Get
            Set(ByVal value As Double)
                _curveflow = value
            End Set
        End Property

        ''' <summary>Gets or sets the system resistance head at the operating point (m).</summary>
        Public Property CurveSysHead() As Double
            Get
                Return _curvesyshead
            End Get
            Set(ByVal value As Double)
                _curvesyshead = value
            End Set
        End Property

        ''' <summary>Gets or sets the shaft power at the operating point read from the power curve (kW).</summary>
        Public Property CurvePower() As Double
            Get
                Return _curvepower
            End Get
            Set(ByVal value As Double)
                _curvepower = value
            End Set
        End Property

        ''' <summary>Gets or sets the NPSHr at the operating point read from the NPSHr curve (m).</summary>
        Public Property CurveNPSHr() As Double
            Get
                Return _curvenpsh
            End Get
            Set(ByVal value As Double)
                _curvenpsh = value
            End Set
        End Property

        ''' <summary>Gets or sets the efficiency at the operating point read from the efficiency curve (%).</summary>
        Public Property CurveEff() As Double
            Get
                Return _curveeff
            End Get
            Set(ByVal value As Double)
                _curveeff = value
            End Set
        End Property

        ''' <summary>Gets or sets the pump head at the operating point read from the head curve (m).</summary>
        Public Property CurveHead() As Double
            Get
                Return _curvehead
            End Get
            Set(ByVal value As Double)
                _curvehead = value
            End Set
        End Property

        ''' <summary>Gets or sets the calculated outlet pressure of the pump (Pa).</summary>
        Public Property Pout() As Double
            Get
                Return m_pout
            End Get
            Set(ByVal value As Double)
                m_pout = value
            End Set
        End Property

        ''' <summary>Gets or sets the active calculation mode for the pump.</summary>
        Public Property CalcMode() As CalculationMode
            Get
                Return m_cmode
            End Get
            Set(ByVal value As CalculationMode)
                m_cmode = value
            End Set
        End Property

        ''' <summary>
        ''' Gets or sets a value indicating whether the pump should fix the calculation on delta pressure
        ''' rather than recalculating it from other specifications.
        ''' </summary>
        Public Property FixOnDeltaP() As Boolean
            Get
                Return m_FixOnDeltaP
            End Get
            Set(ByVal value As Boolean)
                m_FixOnDeltaP = value
            End Set
        End Property

        ''' <summary>
        ''' Gets or sets a value indicating whether the pump ignores the phase check on the inlet stream,
        ''' allowing calculation even when vapor is detected.
        ''' </summary>
        Public Property IgnorePhase() As Boolean
            Get
                Return m_ignorephase
            End Get
            Set(ByVal value As Boolean)
                m_ignorephase = value
            End Set
        End Property

        ''' <summary>Initializes the physical dimensions list used for dynamic sizing and scaling of the pump.</summary>
        Public Overrides Sub CreateDimensionsList()

            Dimensions = New List(Of IDimension)
            Dimensions.Add(New Dimension With {.Name = DimensionName.Flow, .IsUserDefined = False})
            Dimensions.Add(New Dimension With {.Name = DimensionName.Pressure, .IsUserDefined = False})
            Dimensions.Add(New Dimension With {.Name = DimensionName.PressureDifference, .IsUserDefined = False})
            Dimensions.Add(New Dimension With {.Name = DimensionName.Efficiency, .IsUserDefined = False})
            Dimensions.Add(New Dimension With {.Name = DimensionName.Head, .IsUserDefined = False})
            Dimensions.Add(New Dimension With {.Name = DimensionName.Power, .IsUserDefined = False})

        End Sub

        ''' <summary>Updates the physical dimensions list with the current calculated values from the pump.</summary>
        Public Overrides Sub UpdateDimensionsList()

            Dimensions(0).Value = GetInletMaterialStream(0).GetVolumetricFlow()
            Dimensions(1).Value = Pout
            Dimensions(2).Value = PressureIncrease
            Dimensions(3).Value = Efficiency
            Dimensions(4).Value = Head
            Dimensions(5).Value = HeatDuty

        End Sub

        ''' <summary>Initializes a new default instance of the <see cref="Pump"/> class.</summary>
        Public Sub New()

        End Sub

        ''' <summary>Initializes a new instance of the <see cref="Pump"/> class with a name and description.</summary>
        ''' <param name="name">The component name for this pump.</param>
        ''' <param name="description">A brief description of this pump instance.</param>
        Public Sub New(ByVal name As String, ByVal description As String)

            MyBase.CreateNew()

            Me.ComponentName = name
            Me.ComponentDescription = description

        End Sub

        ''' <summary>Gets or sets the available Net Positive Suction Head (NPSH) at the pump inlet (m).</summary>
        Public Property NPSH() As Nullable(Of Double)
            Get
                Return m_npsh
            End Get
            Set(ByVal value As Nullable(Of Double))
                m_npsh = value
            End Set
        End Property

        ''' <summary>Gets or sets the adiabatic efficiency of the pump as a percentage (0-100).</summary>
        Public Property Eficiencia() As Nullable(Of Double)
            Get
                Return m_eta
            End Get
            Set(ByVal value As Nullable(Of Double))
                m_eta = value
            End Set
        End Property

        ''' <summary>Gets or sets the pressure rise across the pump (Pa).</summary>
        Public Property DeltaP() As Nullable(Of Double)
            Get
                Return m_dp
            End Get
            Set(ByVal value As Nullable(Of Double))
                m_dp = value
            End Set
        End Property

        ''' <summary>Gets or sets the temperature rise across the pump (K).</summary>
        Public Property DeltaT() As Nullable(Of Double)
            Get
                Return m_dt
            End Get
            Set(ByVal value As Nullable(Of Double))
                m_dt = value
            End Set
        End Property

        ''' <summary>Gets or sets the power consumed by the pump (kW).</summary>
        Public Property DeltaQ() As Nullable(Of Double)
            Get
                Return m_DQ
            End Get
            Set(ByVal value As Nullable(Of Double))
                m_DQ = value
            End Set
        End Property

        ''' <summary>Gets or sets the pump head (pressure rise expressed as liquid column height, in m).</summary>
        Public Property Head As Double

        ''' <summary>
        ''' Creates the properties the pump uses in dynamic mode: casing conductance and volume,
        ''' minimum pressure, holdup initialization, and the speed model (inertia, current, target
        ''' and rated speed, motor torque).
        ''' </summary>
        Public Overrides Sub CreateDynamicProperties()

            AddDynamicProperty("Flow Conductance", L10n.T("Flow Conductance (inverse of Resistance)."), 1, UnitOfMeasure.conductance, 1.0.GetType())
            AddDynamicProperty("Volume", L10n.T("Internal volume of the pump casing."), 0.01, UnitOfMeasure.volume, 1.0.GetType())
            AddDynamicProperty("Minimum Pressure", L10n.T("Minimum dynamic pressure."), 101325.0, UnitOfMeasure.pressure, 1.0.GetType())
            AddDynamicProperty("Initialize using Inlet Stream", L10n.T("Initializes the volume content from the inlet stream."), True, UnitOfMeasure.none, True.GetType())
            AddDynamicProperty("Reset Content", L10n.T("Discards the current holdup at the next run step and builds it again as on a first run (see Initialize using Inlet Stream)."), False, UnitOfMeasure.none, True.GetType())
            AddDynamicProperty("Rotational Inertia", L10n.T("Moment of inertia J of the pump+motor assembly (kg.m2). Set to 0 for instantaneous speed changes."), 0.0, UnitOfMeasure.none, 1.0.GetType())
            AddDynamicProperty("Current Speed", L10n.T("Current rotational speed (RPM)."), 1450.0, UnitOfMeasure.none, 1.0.GetType())
            AddDynamicProperty("Target Speed", L10n.T("Target rotational speed (RPM). Speed ramps towards this value based on inertia."), 1450.0, UnitOfMeasure.none, 1.0.GetType())
            AddDynamicProperty("Motor Torque", L10n.T("Available motor torque (N.m)."), 100.0, UnitOfMeasure.none, 1.0.GetType())
            AddDynamicProperty("Rated Speed", L10n.T("Speed (RPM) at which the pump delivers its full pressure rise. The dynamic pressure rise scales with (Current Speed / Rated Speed)^2, so a pump coasting down loses head."), 1450.0, UnitOfMeasure.none, 1.0.GetType())
            AddDynamicProperty("Integrate Casing Holdup", L10n.T("Integrates the casing volume as a capacity. When False (default) the pump passes the flow through and adds its head to the inlet pressure."), False, UnitOfMeasure.none, True.GetType())

        End Sub

        Private prevM, currentM As Double

        ''' <summary>
        ''' The pump as a pressure-flow element: the flow through it is whatever the network is
        ''' passing, and the outlet takes the inlet pressure plus the head the machine makes at
        ''' that flow and at the speed it is turning at. In Performance Curves mode the head comes
        ''' from the measured map, and otherwise from the conductance of the casing scaled by the
        ''' square of the speed ratio, as the capacity model did.
        ''' </summary>
        <Xml.Serialization.XmlIgnore> <NonSerialized> Private LastInletDensity As Double = 0.0

        Private Sub RunDynamicModelAsPressureFlowElement(currentSpeed As Double)

            Dim ims As MaterialStream = Me.GetInletMaterialStream(0)
            Dim oms As MaterialStream = Me.GetOutletMaterialStream(0)

            If ims Is Nothing OrElse oms Is Nothing Then Exit Sub

            If CalcMode = CalculationMode.PositiveDisplacement Then
                RunDynamicModelAsFlowSource(ims, oms, currentSpeed)
                Exit Sub
            End If

            Dim Wi = ims.GetMassFlow()
            Dim Pi = ims.GetPressure()
            Dim rho = ims.Phases(0).Properties.density.GetValueOrDefault
            'on the steps between two equilibrium calculations the inlet may carry no density, and a stream left without
            'flow reports an infinite one: keep the last one, or the head comes out NaN and so does the outlet pressure
            If rho > 0.0 AndAlso Not Double.IsNaN(rho) AndAlso Not Double.IsInfinity(rho) Then
                LastInletDensity = rho
            ElseIf LastInletDensity > 0.0 Then
                rho = LastInletDensity
            End If

            Dim head As Double = Double.NaN
            Dim eff As Double = Me.Eficiencia.GetValueOrDefault / 100

            'a stopped pump makes no head: the curve read at zero speed came back at the measured speed
            If currentSpeed <= 0.0 Then head = 0.0

            If CalcMode = CalculationMode.Curves AndAlso rho > 0.0 AndAlso Wi >= 0.0 AndAlso currentSpeed > 0.0 Then
                Try
                    Dim reading As CurveReading
                    Try
                        reading = ReadOperatingPoint(Wi / rho, currentSpeed)
                    Catch exr As ArgumentException
                        'past the end of the measured curve: read its end instead (a flat extension). The
                        'conductance below grows with the square of the flow and ran the head away.
                        Dim q = ClampToHeadCurve(Wi / rho, currentSpeed)
                        If Double.IsNaN(q) Then Throw
                        reading = ReadOperatingPoint(q, currentSpeed)
                    End Try
                    head = reading.Head
                    CurveHead = reading.Head
                    CurveSysHead = reading.Head
                    CurveNPSHr = reading.NPSHr
                    CurveFlow = Wi / rho
                    If Not Double.IsNaN(reading.Efficiency) AndAlso reading.Efficiency > 0.0 Then
                        eff = reading.Efficiency
                        CurveEff = reading.Efficiency * 100
                    End If
                Catch ex As Exception
                    'off the map: the conductance below keeps the run going
                    head = Double.NaN
                End Try
            End If

            Dim DeltaPdyn As Double

            If Double.IsNaN(head) Then
                Dim Kr As Double = GetDynamicProperty("Flow Conductance")
                DeltaPdyn = (Wi / Kr) ^ 2
                Dim ratedSpeed As Double = GetDynamicProperty("Rated Speed")
                If ratedSpeed > 0.0 Then DeltaPdyn *= (currentSpeed / ratedSpeed) ^ 2
                If rho > 0.0 Then head = DeltaPdyn / 9.81 / rho
            Else
                DeltaPdyn = head * 9.81 * rho
            End If

            If eff <= 0.0 Then eff = 0.75

            Me.DeltaP = DeltaPdyn
            Me.Head = head
            Me.Pout = Pi + DeltaPdyn
            Me.DeltaQ = If(Wi > 0.0, Wi * 9.81 * head / eff / 1000.0, 0.0)

            'the fluid takes the useful part of the shaft power, as the steady state has it
            Dim H2 = ims.GetMassEnthalpy() + If(Wi > 0.0, Me.DeltaQ.GetValueOrDefault * eff / Wi, 0.0)

            oms.AssignFromPhase(PhaseLabel.Mixture, ims, False)
            oms.SetTemperature(ims.GetTemperature())
            oms.SetMassEnthalpy(H2)
            oms.SetMassFlow(Wi)
            oms.SetPressure(Pi + DeltaPdyn)
            'the stream recalculates itself on its own spec: on temperature and pressure it would flash
            'at the temperature written above and throw the enthalpy away
            oms.SpecType = StreamSpec.Pressure_and_Enthalpy
            oms.AtEquilibrium = False

            Dim esin As Streams.EnergyStream = Me.GetInletEnergyStream(1)
            If esin IsNot Nothing Then
                esin.EnergyFlow = Me.DeltaQ.GetValueOrDefault
                esin.GraphicObject.Calculated = True
            End If

        End Sub
        ''' <summary>
        ''' The positive displacement machine in dynamics: it is the element that sets the flow
        ''' of the line, the volume it displaces at the speed it is turning, and the pressure is
        ''' whatever the line imposes, up to the setting of its relief valve. This is the
        ''' opposite causality of a centrifugal machine, and the reason a displacement pump
        ''' against a closed discharge needs a relief while a centrifugal one does not.
        ''' </summary>
        Private Sub RunDynamicModelAsFlowSource(ims As MaterialStream, oms As MaterialStream, currentSpeed As Double)

            Dim rho = ims.Phases(0).Properties.density.GetValueOrDefault
            Dim Pi = ims.GetPressure()

            Dim qd = Displacement * (currentSpeed / 60.0) * (VolumetricEfficiency / 100.0)
            Dim Wd = qd * rho

            DeliveredVolumetricFlow = qd
            DeliveredMassFlow = Wd

            'the discharge pressure is the one the line downstream is holding, and the relief
            'is what caps it
            Dim P2 = Math.Max(oms.GetPressure(), Pi)
            If ReliefPressure > 0.0 AndAlso P2 > ReliefPressure Then P2 = ReliefPressure

            Dim eff = Me.Eficiencia.GetValueOrDefault / 100
            If eff <= 0.0 Then eff = 0.9

            Me.DeltaP = P2 - Pi
            Me.Pout = P2
            Me.DeltaQ = qd * (P2 - Pi) / 1000.0 / eff
            If rho > 0.0 Then Me.Head = (P2 - Pi) / 9.81 / rho

            Dim H2 = ims.GetMassEnthalpy() + If(Wd > 0.0, Me.DeltaQ.GetValueOrDefault * eff / Wd, 0.0)

            ims.SetMassFlow(Wd)

            oms.AssignFromPhase(PhaseLabel.Mixture, ims, False)
            oms.SetTemperature(ims.GetTemperature())
            oms.SetMassEnthalpy(H2)
            oms.SetMassFlow(Wd)
            oms.SetPressure(P2)
            'the stream recalculates itself on its own spec: on temperature and pressure it would flash
            'at the temperature written above and throw the enthalpy away
            oms.SpecType = StreamSpec.Pressure_and_Enthalpy
            oms.AtEquilibrium = False

            Dim esin As Streams.EnergyStream = Me.GetInletEnergyStream(1)
            If esin IsNot Nothing Then
                esin.EnergyFlow = Me.DeltaQ.GetValueOrDefault
                esin.GraphicObject.Calculated = True
            End If

        End Sub

        ''' <summary>
        ''' Advances the pump one integration step in dynamic mode. The speed ramps towards the
        ''' target speed, limited by the motor torque and the rotational inertia. By default the
        ''' pump then acts as a pressure-flow element (a flow source in PositiveDisplacement mode);
        ''' with Integrate Casing Holdup set, the casing volume is integrated as a capacity.
        ''' </summary>
        Public Overrides Sub RunDynamicModel()

            Dim integratorID = FlowSheet.DynamicsManager.ScheduleList(FlowSheet.DynamicsManager.CurrentSchedule).CurrentIntegrator
            Dim integrator = FlowSheet.DynamicsManager.IntegratorList(integratorID)

            Dim timestep = integrator.IntegrationStep.TotalSeconds
            If integrator.RealTime Then timestep = Convert.ToDouble(integrator.RealTimeStepMs) / 1000.0

            Dim J As Double = GetDynamicProperty("Rotational Inertia")
            Dim currentSpeed As Double = GetDynamicProperty("Current Speed")
            Dim targetSpeed As Double = GetDynamicProperty("Target Speed")
            Dim motorTorque As Double = GetDynamicProperty("Motor Torque")

            If J > 0 AndAlso motorTorque > 0 Then
                Dim omega = currentSpeed * 2.0 * Math.PI / 60.0
                Dim omegaTarget = targetSpeed * 2.0 * Math.PI / 60.0
                Dim accel = Math.Sign(omegaTarget - omega) * motorTorque / J
                omega = omega + accel * timestep
                If Math.Sign(omega - omegaTarget) = Math.Sign(accel) Then omega = omegaTarget
                currentSpeed = omega * 60.0 / (2.0 * Math.PI)
                If currentSpeed < 0 Then currentSpeed = 0
                SetDynamicProperty("Current Speed", currentSpeed)
            Else
                currentSpeed = targetSpeed
                SetDynamicProperty("Current Speed", currentSpeed)
            End If

            'The casing of a pump is a small volume full of liquid. Integrating it against a rigid
            'volume makes the machine a capacity, and with a liquid inside, any mismatch between the
            'flow in and the flow out moves the pressure by hundreds of bar within one step: the
            'model is too stiff for any step a user would choose. A pump in a pressure-flow network
            'is not a capacity at all; it is the element that adds head to the line. So by default it
            'passes the flow through and hands its outlet the inlet pressure plus the head it makes,
            'and the capacity of the system sits where it physically is, in the vessels around it.
            'The casing inventory remains available for whoever wants it.
            If Not CBool(GetDynamicProperty("Integrate Casing Holdup")) Then
                RunDynamicModelAsPressureFlowElement(currentSpeed)
                Exit Sub
            End If

            Dim Vol As Double = GetDynamicProperty("Volume")
            Dim Kr As Double = GetDynamicProperty("Flow Conductance")
            Dim Pmin As Double = GetDynamicProperty("Minimum Pressure")
            Dim InitializeFromInlet As Boolean = GetDynamicProperty("Initialize using Inlet Stream")
            Dim Reset As Boolean = GetDynamicProperty("Reset Content")

            If Reset Then
                AccumulationStream = Nothing
                SetDynamicProperty("Reset Content", 0)
            End If

            Dim ims As MaterialStream = Me.GetInletMaterialStream(0)
            Dim oms As MaterialStream = Me.GetOutletMaterialStream(0)

            If AccumulationStream Is Nothing Then
                If InitializeFromInlet Then
                    AccumulationStream = ims.CloneXML
                Else
                    AccumulationStream = ims.Subtract(oms, timestep)
                End If
                Dim density = AccumulationStream.Phases(0).Properties.density.GetValueOrDefault
                AccumulationStream.SetMassFlow(density * Vol)
                AccumulationStream.SpecType = StreamSpec.Temperature_and_Pressure
                AccumulationStream.PropertyPackage = PropertyPackage
                AccumulationStream.PropertyPackage.CurrentMaterialStream = AccumulationStream
                AccumulationStream.Calculate()
            Else
                AccumulationStream.SetFlowsheet(FlowSheet)
                If ims.GetMassFlow() > 0 Then AccumulationStream = AccumulationStream.Add(ims, timestep)
                AccumulationStream.PropertyPackage.CurrentMaterialStream = AccumulationStream
                AccumulationStream.Calculate()
                If oms.GetMassFlow() > 0 Then AccumulationStream = AccumulationStream.Subtract(oms, timestep)
                If AccumulationStream.GetMassFlow <= 0.0 Then AccumulationStream.SetMassFlow(0.0)
            End If

            AccumulationStream.SetFlowsheet(FlowSheet)

            Dim M = AccumulationStream.GetMolarFlow()
            Dim Temperature = AccumulationStream.GetTemperature()
            Dim Pressure = AccumulationStream.GetPressure()

            If M > 0 Then
                prevM = currentM
                currentM = Vol / M
                PropertyPackage.CurrentMaterialStream = AccumulationStream
                If Pressure > 0 Then
                    If prevM = 0.0 Or integrator.ShouldCalculateEquilibrium Then
                        Dim result = PropertyPackage.CalculateEquilibrium2(FlashCalculationType.VolumeTemperature, currentM, Temperature, Pressure)
                        Pressure = result.CalculatedPressure
                    Else
                        If prevM > 0 Then Pressure = currentM / prevM * Pressure
                    End If
                Else
                    Pressure = Pmin
                End If
            Else
                Pressure = Pmin
            End If

            AccumulationStream.SetPressure(Pressure)

            Dim Wi = ims.GetMassFlow()
            Dim DeltaP As Double

            Dim rho = AccumulationStream.Phases(0).Properties.density.GetValueOrDefault
            Dim curvehead As Double = Double.NaN

            If CalcMode = CalculationMode.Curves AndAlso rho > 0.0 AndAlso Wi > 0.0 Then

                'a pump described by its curves keeps using them while it runs: the head is read at
                'the flow it is passing and at the speed it is turning at on this step, which is what
                'the drive of a variable-speed pump moves. Between measured speeds the sets are
                'blended, as in the steady state.
                Try
                    Dim reading = ReadOperatingPoint(Wi / rho, currentSpeed)
                    curvehead = reading.Head
                    CurveHead = reading.Head
                    CurveSysHead = reading.Head
                    CurveNPSHr = reading.NPSHr
                    CurveFlow = Wi / rho
                    If Not Double.IsNaN(reading.Efficiency) Then CurveEff = reading.Efficiency * 100
                Catch ex As Exception
                    'off the map (a flow the curves do not cover, or no curve at this speed): the
                    'resistance model below keeps the integration going instead of stopping it
                    curvehead = Double.NaN
                End Try

            End If

            If Double.IsNaN(curvehead) Then

                DeltaP = (Wi / Kr) ^ 2

                'affinity law: the pressure rise falls with the square of the speed ratio, so a tripped
                'pump stops boosting the pressure as it coasts down. Flowsheets saved before this
                'property existed read the default, which reproduces the speed-independent result.
                Dim ratedSpeed As Double = GetDynamicProperty("Rated Speed")
                If ratedSpeed > 0.0 Then DeltaP *= (currentSpeed / ratedSpeed) ^ 2

            Else

                DeltaP = curvehead * 9.81 * rho

            End If

            ims.SetPressure(Pressure)
            oms.AssignFromPhase(PhaseLabel.Mixture, AccumulationStream, False)
            oms.SetTemperature(AccumulationStream.GetTemperature)
            oms.SetMassEnthalpy(AccumulationStream.GetMassEnthalpy)
            oms.SetPressure(Pressure + DeltaP)
            'the stream recalculates itself on its own spec: on temperature and pressure it would flash
            'at the temperature written above and throw the enthalpy away
            oms.SpecType = StreamSpec.Pressure_and_Enthalpy
            oms.AtEquilibrium = False

        End Sub

        ''' <summary>
        ''' Interpolates a pump performance curve at the flow rate the pump is passing, scaling the
        ''' curve from the speed it was measured at to the speed the pump runs at.
        ''' </summary>
        ''' <param name="x">Flow rate of each curve point (m3/s), in the order entered by the user.</param>
        ''' <param name="y">Curve value at each point in <paramref name="x"/>, in SI units.</param>
        ''' <param name="qli">Volumetric flow rate the pump is passing (m3/s).</param>
        ''' <param name="curvename">Name of the curve, used in error messages.</param>
        ''' <param name="sratio">Operating speed over the speed the curve was measured at.</param>
        ''' <returns>The curve value read at the equivalent flow rate, unscaled.</returns>
        Private Function InterpolateCurve(x As List(Of Double), y As List(Of Double), qli As Double, curvename As String, sratio As Double) As Double

            If x.Count = 0 Then
                Throw New ArgumentException(L10n.T("The pump {0} curve is enabled but doesn't have any data points.", curvename))
            End If

            'the barycentric weights are built for the nodes in ascending order,
            'so the values must be reordered together with them.
            Dim order = Enumerable.Range(0, x.Count).OrderBy(Function(i) x(i)).ToArray()
            Dim xs = order.Select(Function(i) x(i)).ToArray()
            Dim ys = order.Select(Function(i) y(i)).ToArray()

            'the curve was measured at one speed and the pump may run at another, so the flow rates it
            'can actually cover are the measured ones scaled by the speed ratio. Report the range in
            'those terms: the equivalent flow rate on the measured curve is an internal quantity that
            'appears nowhere in the user's flowsheet.
            Dim qmin = xs.First() * sratio
            Dim qmax = xs.Last() * sratio
            Dim tol = (qmax - qmin) * 0.0001

            If qli < qmin - tol Or qli > qmax + tol Then
                Dim vunit = "m3/s"
                Dim uom = FlowSheet?.FlowsheetOptions?.SelectedUnitSystem
                If uom IsNot Nothing AndAlso uom.volumetricFlow <> "" Then vunit = uom.volumetricFlow
                Dim atspeed = ""
                If sratio <> 1.0 Then atspeed = String.Format(" at {0} RPM", EffectiveSpeed)
                Throw New ArgumentException(L10n.T("The pump is operating outside the range of its {0} curve{1} (flow rate: {2} {5}, curve range: {3} to {4} {5}).", curvename, atspeed, qli.ConvertFromSI(vunit), qmin.ConvertFromSI(vunit), qmax.ConvertFromSI(vunit), vunit))
            End If

            If xs.Length = 1 Then Return ys(0)

            Dim w As Double() = Nothing

            ratinterpolation.buildfloaterhormannrationalinterpolant(xs, xs.Length, 1, w)

            Return polinterpolation.barycentricinterpolation(xs, ys, w, xs.Length, qli / sratio)

        End Function

        ''' <summary>
        ''' The operating point read off the performance curves, in SI units. Efficiency and power
        ''' are NaN when their curve is not enabled and the caller has to fall back to the pump's
        ''' fixed efficiency and to the hydraulic power.
        ''' </summary>
        Private Structure CurveReading
            Public Head As Double
            Public NPSHr As Double
            Public Efficiency As Double
            Public Power As Double
        End Structure

        ''' <summary>
        ''' Reads one measured curve set at the flow rate the pump is passing, scaling it from the
        ''' speed it was measured at with the affinity laws: the operating point sits at
        ''' <c>qli/sratio</c> on the measured curves, head and NPSHr scale with <c>sratio^2</c>,
        ''' power with <c>sratio^3</c>, and efficiency is invariant along the affinity parabola.
        ''' </summary>
        ''' <summary>
        ''' The flow rate brought inside the head curve of a single measured set, scaled to the speed the
        ''' pump runs at; NaN for a dataset of several speeds or a curve with no points.
        ''' </summary>
        Private Function ClampToHeadCurve(qli As Double, speed As Double) As Double
            If MeasuredCurveSets().Count > 1 Then Return Double.NaN
            Dim c = PumpCurveSet.CurveHead
            Dim n = Math.Min(c.x.Count, c.y.Count)
            If n = 0 Then Return Double.NaN
            Dim xs = Enumerable.Range(0, n).Select(Function(i) SystemsOfUnits.Converter.ConvertToSI(c.xunit, c.x(i))).ToList()
            Dim sratio = If(speed > 0.0 AndAlso PumpCurveSet.ImpellerSpeed > 0.0, speed / PumpCurveSet.ImpellerSpeed, 1.0)
            Dim qmin = xs.Min() * sratio
            Dim qmax = xs.Max() * sratio
            Dim margin = (qmax - qmin) * 0.00001
            Return Math.Max(qmin + margin, Math.Min(qmax - margin, qli))
        End Function

        Private Function ReadCurveSet(cset As PumpOps.CurveSet, qli As Double, sratio As Double) As CurveReading

            Dim chead = cset.CurveHead
            Dim cnpsh = cset.CurveNPSHr
            Dim ceff = cset.CurveEfficiency
            Dim cpower = cset.CurvePower

            Dim xhead, yhead, xnpsh, ynpsh, xeff, yeff, xpower, ypower As New List(Of Double)

            Dim i As Integer

            For i = 0 To Math.Min(chead.x.Count, chead.y.Count) - 1
                xhead.Add(SystemsOfUnits.Converter.ConvertToSI(chead.xunit, chead.x(i)))
                yhead.Add(SystemsOfUnits.Converter.ConvertToSI(chead.yunit, chead.y(i)))
            Next
            For i = 0 To Math.Min(cnpsh.x.Count, cnpsh.y.Count) - 1
                xnpsh.Add(SystemsOfUnits.Converter.ConvertToSI(cnpsh.xunit, cnpsh.x(i)))
                ynpsh.Add(SystemsOfUnits.Converter.ConvertToSI(cnpsh.yunit, cnpsh.y(i)))
            Next
            For i = 0 To Math.Min(ceff.x.Count, ceff.y.Count) - 1
                xeff.Add(SystemsOfUnits.Converter.ConvertToSI(ceff.xunit, ceff.x(i)))
                If ceff.yunit = "%" Then
                    yeff.Add(ceff.y(i) / 100)
                Else
                    yeff.Add(ceff.y(i))
                End If
            Next
            For i = 0 To Math.Min(cpower.x.Count, cpower.y.Count) - 1
                xpower.Add(SystemsOfUnits.Converter.ConvertToSI(cpower.xunit, cpower.x(i)))
                ypower.Add(SystemsOfUnits.Converter.ConvertToSI(cpower.yunit, cpower.y(i)))
            Next

            If Not chead.Enabled Then
                Throw New ArgumentException(L10n.T("The head curve must be enabled to run the pump in Curves mode."))
            End If

            Dim reading As New CurveReading

            reading.Head = InterpolateCurve(xhead, yhead, qli, "head", sratio) * sratio ^ 2

            If cnpsh.Enabled Then
                reading.NPSHr = InterpolateCurve(xnpsh, ynpsh, qli, "NPSHr", sratio) * sratio ^ 2
            Else
                reading.NPSHr = 0.0
            End If

            If ceff.Enabled Then
                reading.Efficiency = InterpolateCurve(xeff, yeff, qli, "efficiency", sratio)
            Else
                reading.Efficiency = Double.NaN
            End If

            If cpower.Enabled Then
                reading.Power = InterpolateCurve(xpower, ypower, qli, "power", sratio) * sratio ^ 3
            Else
                reading.Power = Double.NaN
            End If

            Return reading

        End Function

        ''' <summary>
        ''' Reads the operating point at the speed the pump runs at. With a single measured curve set
        ''' the speed is covered by the affinity laws, which is what a pump with one published curve
        ''' allows. With a dataset measured at several speeds, the point is read off the two sets that
        ''' bracket the operating speed and interpolated linearly between them, which follows the
        ''' measured efficiency instead of assuming it constant. Above the highest measured speed or
        ''' below the lowest, the nearest set is scaled by the affinity laws and the flowsheet log
        ''' says so.
        ''' </summary>
        Private Function ReadOperatingPoint(qli As Double) As CurveReading

            Return ReadOperatingPoint(qli, EffectiveSpeed)

        End Function

        ''' <summary>
        ''' The operating point at a given speed, which the dynamic model uses with the speed the
        ''' pump is turning at on this step rather than the steady-state operating speed.
        ''' </summary>
        Private Function ReadOperatingPoint(qli As Double, speed As Double) As CurveReading

            Dim sets = MeasuredCurveSets()

            If sets.Count <= 1 Then

                Dim sratio As Double = 1.0

                If speed > 0.0 AndAlso speed <> PumpCurveSet.ImpellerSpeed Then
                    If PumpCurveSet.ImpellerSpeed <= 0.0 Then
                        Throw New ArgumentException(L10n.T("The pump has an operating speed but the speed its curves were measured at (Impeller Speed) is not defined, so the curves cannot be scaled."))
                    End If
                    sratio = speed / PumpCurveSet.ImpellerSpeed
                End If

                If DebugMode Then AppendDebugLine(String.Format("Speed ratio: {0} ({1} RPM over the {2} RPM the curves were measured at)", sratio, speed, PumpCurveSet.ImpellerSpeed))

                Return ReadCurveSet(PumpCurveSet, qli, sratio)

            End If

            Dim lowest = sets.First()
            Dim highest = sets.Last()

            If speed <= lowest.Key OrElse speed >= highest.Key Then

                Dim nearest = If(speed <= lowest.Key, lowest, highest)
                Dim sratio = speed / nearest.Key

                If sratio <> 1.0 Then
                    FlowSheet?.ShowMessage(L10n.T("{0}: {1} RPM is outside the measured curve sets ({2} to {3} RPM). The set at {4} RPM was scaled with the affinity laws.", GraphicObject?.Tag, speed, lowest.Key, highest.Key, nearest.Key),
                                           IFlowsheet.MessageType.Warning)
                End If

                If DebugMode Then AppendDebugLine(String.Format("Speed {0} RPM outside the measured sets; scaling the {1} RPM set by {2}", speed, nearest.Key, sratio))

                Return ReadCurveSet(nearest.Value, qli, sratio)

            End If

            Dim lower = sets.Last(Function(kvp) kvp.Key <= speed)
            Dim upper = sets.First(Function(kvp) kvp.Key >= speed)

            If lower.Key = upper.Key Then Return ReadCurveSet(lower.Value, qli, 1.0)

            Dim w = (speed - lower.Key) / (upper.Key - lower.Key)

            If DebugMode Then AppendDebugLine(String.Format("Speed {0} RPM read between the {1} and {2} RPM sets (weight {3})", speed, lower.Key, upper.Key, w))

            Dim a = ReadCurveSet(lower.Value, qli, 1.0)
            Dim b = ReadCurveSet(upper.Value, qli, 1.0)

            Dim blended As New CurveReading

            blended.Head = Blend(a.Head, b.Head, w)
            blended.NPSHr = Blend(a.NPSHr, b.NPSHr, w)
            blended.Efficiency = Blend(a.Efficiency, b.Efficiency, w)
            blended.Power = Blend(a.Power, b.Power, w)

            Return blended

        End Function

        ''' <summary>
        ''' Linear blend of the same quantity read off two curve sets. A quantity missing from either
        ''' set stays missing, so the caller falls back for it rather than using half of one set.
        ''' </summary>
        Private Shared Function Blend(a As Double, b As Double, w As Double) As Double

            If Double.IsNaN(a) OrElse Double.IsNaN(b) Then Return Double.NaN

            Return a + (b - a) * w

        End Function

        ''' <summary>
        ''' Performs the pump steady-state calculation. Determines outlet pressure, temperature,
        ''' enthalpy, power consumption, and NPSH based on the active <see cref="CalcMode"/>.
        ''' </summary>
        ''' <param name="args">
        ''' Optional array of simulation objects: (0) inlet material stream, (1) outlet material stream,
        ''' (2) inlet energy stream. Pass <c>Nothing</c> to resolve streams from the flowsheet connections.
        ''' </param>
        Public Overrides Sub Calculate(Optional ByVal args As Object = Nothing)

            Dim IObj As Inspector.InspectorItem = Inspector.Host.GetNewInspectorItem()

            Inspector.Host.CheckAndAdd(IObj, "", "Calculate", If(GraphicObject IsNot Nothing, GraphicObject.Tag, "Temporary Object") & " (" & GetDisplayName() & ")", GetDisplayName() & " Calculation Routine", True)

            IObj?.SetCurrent()

            IObj?.Paragraphs.Add("The calculation method for the pump is different for the two 
                            cases (when the provided delta-p or the potency of the energy 
                            stream is used). In the first method, we have the following 
                            sequence:")

            IObj?.Paragraphs.Add("- Outlet stream enthalpy:")

            IObj?.Paragraphs.Add("<m>H_{2}=H_{1}+\frac{\Delta P}{\rho},</m>")

            IObj?.Paragraphs.Add("- Pump discharge pressure:")

            IObj?.Paragraphs.Add("<m>P_{2}=P_{1}+\Delta P</m>")

            IObj?.Paragraphs.Add("- Pump required power:")

            IObj?.Paragraphs.Add("<m>Pot=\frac{W(H_{2}-H_{1})}{\eta},</m>")

            IObj?.Paragraphs.Add("where:")

            IObj?.Paragraphs.Add("<mi>Pot</mi> pump power")

            IObj?.Paragraphs.Add("<mi>W</mi> mass flow")

            IObj?.Paragraphs.Add("<mi>H_{2}</mi> outlet stream specific enthalpy")

            IObj?.Paragraphs.Add("<mi>H_{1}</mi> inlet stream specific enthalpy")

            IObj?.Paragraphs.Add("<mi>\eta</mi> pump efficiency")

            IObj?.Paragraphs.Add("- Outlet temperature: PH Flash (with P2 and H2).")

            IObj?.Paragraphs.Add("In the second case (calculated outlet pressure), we have the 
                                following sequence:")

            IObj?.Paragraphs.Add("- Outlet stream enthalpy:")

            IObj?.Paragraphs.Add("<m>H_{2}=H_{1}+\frac{Pot\,\eta}{W},</m>")

            IObj?.Paragraphs.Add("- <mi>\Delta P</mi>:")

            IObj?.Paragraphs.Add("<m>\Delta P=\rho(H_{2}-H_{1}),</m>")

            IObj?.Paragraphs.Add("- Discharge pressure:")

            IObj?.Paragraphs.Add("<m>P_{2}=P_{1}+\Delta P</m>")

            IObj?.Paragraphs.Add("- Outlet temperature: PH Flash.")

            If args Is Nothing Then
                If Not Me.GraphicObject.OutputConnectors(0).IsAttached Then
                    'Call function to calculate flowsheet
                    Throw New Exception(FlowSheet.GetTranslatedString("Verifiqueasconexesdo"))
                ElseIf Not Me.GraphicObject.InputConnectors(0).IsAttached Then
                    'Call function to calculate flowsheet
                    Throw New Exception(FlowSheet.GetTranslatedString("Verifiqueasconexesdo"))
                End If
            End If

            Dim msin, msout As MaterialStream, esin As Streams.EnergyStream

            If args Is Nothing Then
                msin = FlowSheet.SimulationObjects(Me.GraphicObject.InputConnectors(0).AttachedConnector.AttachedFrom.Name)
                msout = FlowSheet.SimulationObjects(Me.GraphicObject.OutputConnectors(0).AttachedConnector.AttachedTo.Name)
                esin = GetInletEnergyStream(1)
            Else
                msin = args(0)
                msout = args(1)
                esin = args(2)
            End If

            If msin.Phases(2).Properties.molarfraction.GetValueOrDefault() > 0.001 Then
                FlowSheet.ShowMessage(GraphicObject.Tag + ": " + FlowSheet.GetTranslatedString("Vapor phase detected in pump inlet"), IFlowsheet.MessageType.Warning)
            End If

            'The head and the power come from the liquid part of the feed. With no liquid at all the
            'pump would report zero power and a meaningless outlet, so it stops here instead.
            If msin.Phases(0).Properties.massflow.GetValueOrDefault() > 0.0 AndAlso
                msin.Phases(1).Properties.massflow.GetValueOrDefault() <= 0.0 Then
                Throw New ArgumentException(L10n.T("The inlet stream doesn't carry any liquid, so the pump doesn't have anything to move. Cool or pressurise the feed until it condenses, or use a compressor if it is a gas."))
            End If

            Me.PropertyPackage.CurrentMaterialStream = msin

            Me.PropertyPackage.CurrentMaterialStream.Validate()

            Dim Ti, Pi, Hi, Wi, rho_li, qli, ei, ein, T2, P2, H2 As Double

            Ti = msin.Phases(0).Properties.temperature.GetValueOrDefault
            Pi = msin.Phases(0).Properties.pressure.GetValueOrDefault
            rho_li = msin.Phases(1).Properties.density.GetValueOrDefault
            qli = msin.Phases(1).Properties.volumetric_flow.GetValueOrDefault
            Hi = msin.Phases(0).Properties.enthalpy.GetValueOrDefault
            Wi = msin.Phases(0).Properties.massflow.GetValueOrDefault
            ei = Hi * Wi
            ein = ei

            If qli = 0.0 Then
                DeltaT = 0.0
                DeltaQ = 0.0
                If CalcMode <> CalculationMode.EnergyStream And esin IsNot Nothing Then
                    esin.EnergyFlow = 0.0
                    If args Is Nothing Then esin.GraphicObject.Calculated = True
                End If
                If CalcMode <> CalculationMode.Delta_P Then
                    DeltaP = Pout - Pi
                End If
                If CalcMode <> CalculationMode.OutletPressure Then
                    Pout = Pi + DeltaP
                End If
                If Not DebugMode Then
                    With msout
                        .Phases(0).Properties.temperature = Ti
                        .Phases(0).Properties.pressure = Pout
                        .Phases(0).Properties.enthalpy = Hi
                        Dim comp As BaseClasses.Compound
                        Dim i As Integer = 0
                        For Each comp In .Phases(0).Compounds.Values
                            comp.MoleFraction = msin.Phases(0).Compounds(comp.Name).MoleFraction
                            comp.MassFraction = msin.Phases(0).Compounds(comp.Name).MassFraction
                            i += 1
                        Next
                        .Phases(0).Properties.massflow = msin.Phases(0).Properties.massflow.GetValueOrDefault
                        .DefinedFlow = FlowSpec.Mass
                        .SpecType = Interfaces.Enums.StreamSpec.Pressure_and_Enthalpy
                    End With
                Else
                    AppendDebugLine("Calculation finished successfully.")
                End If
                Exit Sub
            End If

            If DebugMode Then AppendDebugLine(String.Format("Property Package: {0}", Me.PropertyPackage.Name))
            If DebugMode Then AppendDebugLine(String.Format("Input variables: T = {0} K, P = {1} Pa, H = {2} kJ/kg, W = {3} kg/s, Liquid Flow = {4} m3/s", Ti, Pi, Hi, Wi, qli))

            If DebugMode Then AppendDebugLine("Calculation mode: " & CalcMode.ToString)

            IObj?.Paragraphs.Add("Calculation mode: " & CalcMode.ToString)

            IObj?.Paragraphs.Add("<h3>Input Variables</h3>")

            IObj?.Paragraphs.Add(String.Format("<mi>W</mi>: {0} kg/s", Wi))
            IObj?.Paragraphs.Add(String.Format("<mi>P_1</mi>: {0} Pa", Pi))
            IObj?.Paragraphs.Add(String.Format("<mi>H_1</mi>: {0} kJ/kg", Hi))
            IObj?.Paragraphs.Add(String.Format("<mi>S_1</mi>: {0} K", T2))
            IObj?.Paragraphs.Add(String.Format("<mi>\eta</mi>: {0} %", Eficiencia.GetValueOrDefault))

            Select Case Me.CalcMode

                Case CalculationMode.Curves

                    If DebugMode Then AppendDebugLine(String.Format("Getting operating point..."))

                    'get operating points
                    Dim head, npshr, eff, power As Double

                    Dim reading As CurveReading = ReadOperatingPoint(qli)

                    head = reading.Head
                    npshr = reading.NPSHr

                    If DebugMode Then AppendDebugLine(String.Format("Head: {0} m", head))
                    If DebugMode Then AppendDebugLine(String.Format("NPSHr: {0} m", npshr))

                    Me.CurveHead = head
                    Me.CurveSysHead = head

                    Me.CurveNPSHr = npshr

                    'efficiency
                    If Double.IsNaN(reading.Efficiency) Then
                        eff = Me.Eficiencia.GetValueOrDefault / 100
                    Else
                        eff = reading.Efficiency
                    End If

                    If eff <= 0.0 Then
                        Throw New ArgumentException(L10n.T("The pump efficiency at the operating point must be greater than zero (value: {0} %).", eff * 100))
                    End If

                    If DebugMode Then AppendDebugLine(String.Format("Efficiency: {0} %", eff * 100))

                    Me.CurveEff = eff * 100

                    'we need -> head, power, eff, to calculate P2, H2, T2

                    P2 = Pi + head * 9.81 * rho_li
                    CheckSpec(P2, True, "outlet pressure")

                    Me.DeltaP = P2 - Pi

                    Pout = P2

                    If DebugMode Then AppendDebugLine(String.Format("Outlet Pressure: {0} Pa", P2))

                    Dim tmp As IFlashCalculationResult

                    'power
                    If Double.IsNaN(reading.Power) Then
                        power = Wi * 9.81 * head / eff / 1000
                    Else
                        power = reading.Power
                    End If

                    H2 = Hi + power * eff / Wi

                    If DebugMode Then AppendDebugLine(String.Format("Power: {0} kW", power))

                    CheckSpec(power, True, "power")

                    Me.CurvePower = power

                    Me.DeltaQ = power

                    If DebugMode Then AppendDebugLine(String.Format("Doing a PH flash to calculate outlet temperature... P = {0} Pa, H = {1} kJ/[kg.K]", P2, H2))

                    tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P2, H2, Ti)
                    T2 = tmp.CalculatedTemperature

                    If DebugMode Then AppendDebugLine(String.Format("Calculated outlet temperature T2 = {0} K", T2))

                    CheckSpec(T2, True, "outlet temperature")

                    Me.DeltaT = T2 - Ti

                    Me.Eficiencia = eff * 100

                    Try
                        IObj?.SetCurrent()
                        Dim Pbub = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.TemperatureVaporFraction, Ti, 0.0#, Pi).CalculatedPressure
                        If DebugMode Then AppendDebugLine(String.Format("Calculated bubble pressure: {0} Pa", Pbub))
                        Me.NPSH = (Pi - Pbub) / (rho_li * 9.81)
                    Catch ex As Exception
                        Me.NPSH = Double.PositiveInfinity
                    End Try

                    Me.CurveFlow = qli

                    If esin IsNot Nothing Then
                        'energy stream - update energy flow value (kW)
                        With esin
                            .EnergyFlow = Me.DeltaQ.GetValueOrDefault
                            .GraphicObject.Calculated = True
                        End With
                    End If

                Case CalculationMode.EnergyStream

                    Dim tmp As IFlashCalculationResult

                    'Corrente de EnergyFlow - pegar valor do DH
                    If esin IsNot Nothing Then
                        With esin
                            Me.DeltaQ = .EnergyFlow.GetValueOrDefault 'Wi * (H2 - Hi) / (Me.Eficiencia.GetValueOrDefault / 100)
                        End With
                    End If

                    'the efficient part of the shaft power raises the pressure; all of it reaches the
                    'liquid, the rest as heat, as in the Delta_P and OutletPressure modes
                    P2 = Pi + Me.DeltaQ.GetValueOrDefault * (Me.Eficiencia.GetValueOrDefault / 100) / Wi * rho_li * 1000
                    CheckSpec(P2, True, "outlet pressure")

                    H2 = Hi + Me.DeltaQ.GetValueOrDefault / Wi
                    CheckSpec(H2, False, "outlet enthalpy")

                    DeltaP = P2 - Pi

                    If DebugMode Then AppendDebugLine(String.Format("Doing a PH flash to calculate outlet temperature... P = {0} Pa, H = {1} kJ/[kg.K]", P2, H2))

                    IObj?.SetCurrent()
                    If P2 / Pi > 10 Then
                        Dim P2it As Double = Pi + DeltaP / 10.0
                        While P2it <= P2
                            tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P2it, H2, Ti)
                            T2 = tmp.CalculatedTemperature.GetValueOrDefault
                            P2it += DeltaP / 10.0
                        End While
                    Else
                        tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P2, H2, Ti)
                        T2 = tmp.CalculatedTemperature.GetValueOrDefault
                    End If
                    CheckSpec(T2, True, "outlet temperature")

                    If DebugMode Then AppendDebugLine(String.Format("Calculated outlet temperature T2 = {0} K", T2))

                    Me.DeltaT = T2 - Ti

                    Dim Pbub As Double '= Me.PropertyPackage.DW_CalcPVAP_ISOL(Ti)

                    If DebugMode Then AppendDebugLine(String.Format("Doing a bubble point flash to calculate NPSH... T = {0} K, VF = 0", Ti))

                    Pout = P2

                    Try
                        IObj?.SetCurrent()
                        Pbub = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.TemperatureVaporFraction, Ti, 0.0#, Pi).CalculatedPressure
                        If DebugMode Then AppendDebugLine(String.Format("Calculated bubble pressure: {0} Pa", Pbub))
                        Me.NPSH = (Pi - Pbub) / (rho_li * 9.81)
                    Catch ex As Exception
                        Me.NPSH = Double.PositiveInfinity
                    End Try

                Case CalculationMode.Power

                    Dim tmp As IFlashCalculationResult

                    If esin IsNot Nothing Then
                        'Corrente de EnergyFlow - pegar valor do DH
                        With esin
                            .EnergyFlow = Me.DeltaQ
                        End With
                    End If

                    'the efficient part of the shaft power raises the pressure; all of it reaches the
                    'liquid, the rest as heat, as in the Delta_P and OutletPressure modes
                    P2 = Pi + Me.DeltaQ.GetValueOrDefault * (Me.Eficiencia.GetValueOrDefault / 100) / Wi * rho_li * 1000
                    CheckSpec(P2, True, "outlet pressure")

                    H2 = Hi + Me.DeltaQ.GetValueOrDefault / Wi
                    CheckSpec(H2, False, "outlet enthalpy")

                    DeltaP = P2 - Pi

                    If DebugMode Then AppendDebugLine(String.Format("Doing a PH flash to calculate outlet temperature... P = {0} Pa, H = {1} kJ/[kg.K]", P2, H2))

                    IObj?.SetCurrent()
                    If P2 / Pi > 10 Then
                        Dim P2it As Double = Pi + DeltaP / 10.0
                        While P2it <= P2
                            tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P2it, H2, Ti)
                            T2 = tmp.CalculatedTemperature.GetValueOrDefault
                            P2it += DeltaP / 10.0
                        End While
                    Else
                        tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P2, H2, Ti)
                        T2 = tmp.CalculatedTemperature.GetValueOrDefault
                    End If
                    CheckSpec(T2, True, "outlet temperature")

                    If DebugMode Then AppendDebugLine(String.Format("Calculated outlet temperature T2 = {0} K", T2))

                    Me.DeltaT = T2 - Ti

                    If DebugMode Then AppendDebugLine(String.Format("Doing a bubble point flash to calculate NPSH... P = {0} Pa, VF = 0", P2))

                    Try
                        IObj?.SetCurrent()
                        Dim Pbub = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.TemperatureVaporFraction, Ti, 0.0#, Pi).CalculatedPressure
                        If DebugMode Then AppendDebugLine(String.Format("Calculated bubble pressure: {0} Pa", Pbub))
                        Me.NPSH = (Pi - Pbub) / (rho_li * 9.81)
                    Catch ex As Exception
                        Me.NPSH = Double.PositiveInfinity
                    End Try

                Case CalculationMode.PositiveDisplacement

                    'a positive displacement machine is a flow source: it delivers the volume its
                    'displacement and its speed give, whatever the discharge pressure, and the
                    'system decides that pressure. The relief valve is what stops it at the top.
                    Me.PropertyPackage.CurrentMaterialStream = msin

                    If OperatingSpeed <= 0.0 Then
                        Throw New ArgumentException(L10n.T("A positive displacement pump needs its operating speed: the flow it delivers is the displacement times the speed."))
                    End If

                    If Displacement <= 0.0 Then
                        Throw New ArgumentException(L10n.T("A positive displacement pump needs the volume it displaces per revolution."))
                    End If

                    Dim qd = Displacement * (OperatingSpeed / 60.0) * (VolumetricEfficiency / 100.0)

                    DeliveredVolumetricFlow = qd
                    DeliveredMassFlow = qd * rho_li

                    P2 = If(Pout > 0.0, Pout, Pi + Me.DeltaP.GetValueOrDefault)

                    If ReliefPressure > 0.0 AndAlso P2 > ReliefPressure Then
                        FlowSheet?.ShowMessage(L10n.T("{0}: the system asks for {1:F0} Pa at the discharge, above the relief setting of {2:F0} Pa. The relief holds the discharge at its setting.", GraphicObject?.Tag, P2, ReliefPressure), IFlowsheet.MessageType.Warning)
                        P2 = ReliefPressure
                    End If

                    CheckSpec(P2, True, "outlet pressure")

                    Pout = P2
                    Me.DeltaP = P2 - Pi

                    'At steady state the machine passes what it is fed, so the balance closes: the flow its
                    'displacement and speed would deliver is reported, and a mismatch is flagged with the
                    'speed that would deliver the feed. In dynamics it is a flow source (RunDynamicModel).
                    Dim qpass = If(Wi > 0.0, Wi / rho_li, qd)

                    'the shaft power of a displacement machine is the volume it moves against the
                    'pressure difference it moves it against, over the mechanical efficiency
                    Me.DeltaQ = qpass * (P2 - Pi) / 1000.0 / (Me.Eficiencia.GetValueOrDefault / 100)

                    H2 = Hi + Me.DeltaQ.GetValueOrDefault / Math.Max(qpass * rho_li, 0.000000001)
                    CheckSpec(H2, False, "outlet enthalpy")

                    IObj?.SetCurrent()
                    Dim tmppd = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P2, H2, Ti)
                    T2 = tmppd.CalculatedTemperature.GetValueOrDefault
                    CheckSpec(T2, True, "outlet temperature")

                    Me.DeltaT = T2 - Ti

                    If Wi > 0.0 AndAlso Math.Abs(DeliveredMassFlow - Wi) > 0.001 * Wi Then
                        Dim nfeed = OperatingSpeed * Wi / DeliveredMassFlow
                        FlowSheet?.ShowMessage(L10n.T("{0}: the machine displaces {1:G4} kg/s at {2:G4} rpm while the stream feeding it carries {3:G4} kg/s. The steady state passes the feed flow; {4:G4} rpm would deliver it. In a dynamic run the displaced flow sets the line.", GraphicObject?.Tag, DeliveredMassFlow, OperatingSpeed, Wi, nfeed), IFlowsheet.MessageType.Warning)
                    End If

                    Try
                        IObj?.SetCurrent()
                        Dim Pbubpd = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.TemperatureVaporFraction, Ti, 0.0#, Pi).CalculatedPressure
                        Me.NPSH = (Pi - Pbubpd) / (rho_li * 9.81)
                    Catch ex As Exception
                        Me.NPSH = Double.PositiveInfinity
                    End Try

                Case CalculationMode.Delta_P

                    Me.PropertyPackage.CurrentMaterialStream = msin
                    P2 = Pi + Me.DeltaP.GetValueOrDefault
                    CheckSpec(P2, True, "outlet pressure")

                    Pout = P2

                    Me.DeltaQ = (P2 - Pi) / rho_li / 1000 / (Me.Eficiencia.GetValueOrDefault / 100) * Wi

                    H2 = Hi + Me.DeltaQ / Wi
                    CheckSpec(H2, False, "outlet enthalpy")

                    If DebugMode Then AppendDebugLine(String.Format("Doing a PH flash to calculate outlet temperature... P = {0} Pa, H = {1} kJ/[kg.K]", P2, H2))

                    IObj?.SetCurrent()
                    If P2 / Pi > 10 Then
                        Dim H2it As Double = Hi + (H2 - Hi) / 10.0
                        T2 = Ti
                        While H2it <= H2
                            Dim tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P2, H2it, T2)
                            T2 = tmp.CalculatedTemperature.GetValueOrDefault
                            H2it += (H2 - Hi) / 10.0
                        End While
                    Else
                        Dim tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P2, H2, Ti)
                        T2 = tmp.CalculatedTemperature.GetValueOrDefault
                    End If
                    CheckSpec(T2, True, "outlet temperature")

                    If DebugMode Then AppendDebugLine(String.Format("Calculated outlet temperature T2 = {0} K", T2))

                    Me.DeltaT = T2 - Ti

                    If DebugMode Then AppendDebugLine(String.Format("Doing a bubble point flash to calculate NPSH... P = {0} Pa, VF = 0", P2))

                    Try
                        IObj?.SetCurrent()
                        Dim Pbub = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.TemperatureVaporFraction, Ti, 0.0#, Pi).CalculatedPressure
                        If DebugMode Then AppendDebugLine(String.Format("Calculated bubble pressure: {0} Pa", Pbub))
                        Me.NPSH = (Pi - Pbub) / (rho_li * 9.81)
                    Catch ex As Exception
                        Me.NPSH = Double.PositiveInfinity
                    End Try

                    If esin IsNot Nothing Then
                        'energy stream - update energy flow value (kW)
                        With esin
                            .EnergyFlow = Me.DeltaQ.GetValueOrDefault
                            If args Is Nothing Then .GraphicObject.Calculated = True
                        End With
                    End If

                Case CalculationMode.OutletPressure

                    Me.PropertyPackage.CurrentMaterialStream = msin

                    P2 = Me.Pout
                    CheckSpec(P2, True, "outlet pressure")

                    Me.DeltaP = P2 - Pi

                    Me.DeltaQ = (P2 - Pi) / rho_li / 1000 / (Me.Eficiencia.GetValueOrDefault / 100) * Wi

                    H2 = Hi + Me.DeltaQ / Wi
                    CheckSpec(H2, False, "outlet enthalpy")

                    If DebugMode Then AppendDebugLine(String.Format("Doing a PH flash to calculate outlet temperature... P = {0} Pa, H = {1} kJ/[kg.K]", P2, H2))

                    IObj?.SetCurrent()
                    If P2 / Pi > 10 Then
                        Dim H2it As Double = Hi + (H2 - Hi) / 10.0
                        T2 = Ti
                        While H2it <= H2
                            Dim tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P2, H2it, T2)
                            T2 = tmp.CalculatedTemperature.GetValueOrDefault
                            H2it += (H2 - Hi) / 10.0
                        End While
                    Else
                        Dim tmp = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.PressureEnthalpy, P2, H2, Ti)
                        T2 = tmp.CalculatedTemperature.GetValueOrDefault
                    End If
                    CheckSpec(T2, True, "outlet temperature")

                    If DebugMode Then AppendDebugLine(String.Format("Calculated outlet temperature T2 = {0} K", T2))

                    Me.DeltaT = T2 - Ti

                    If DebugMode Then AppendDebugLine(String.Format("Doing a bubble point flash to calculate NPSH... P = {0} Pa, VF = 0", P2))

                    Try
                        IObj?.SetCurrent()
                        Dim Pbub = Me.PropertyPackage.CalculateEquilibrium2(FlashCalculationType.TemperatureVaporFraction, Ti, 0.0#, Pi).CalculatedPressure
                        If DebugMode Then AppendDebugLine(String.Format("Calculated bubble pressure: {0} Pa", Pbub))
                        Me.NPSH = (Pi - Pbub) / (rho_li * 9.81)
                    Catch ex As Exception
                        Me.NPSH = Double.PositiveInfinity
                    End Try

                    If esin IsNot Nothing Then
                        'energy stream - update energy flow value (kW)
                        With esin
                            .EnergyFlow = Me.DeltaQ.GetValueOrDefault
                            If args Is Nothing Then .GraphicObject.Calculated = True
                        End With
                    End If

            End Select

            Head = (P2 - Pi) / (9.81 * rho_li)

            OutletTemperature = T2

            IObj?.Paragraphs.Add("<h3>Results</h3>")

            IObj?.Paragraphs.Add(String.Format("<mi>P_2</mi>: {0} Pa", P2))
            IObj?.Paragraphs.Add(String.Format("<mi>T_2</mi>: {0} Pa", T2))
            IObj?.Paragraphs.Add(String.Format("<mi>H_2</mi>: {0} kJ/kg", H2))

            If Not DebugMode Then

                'Atribuir valores a corrente de materia conectada a jusante
                With msout
                    .AtEquilibrium = False
                    .Phases(0).Properties.temperature = T2
                    .Phases(0).Properties.pressure = P2
                    .Phases(0).Properties.enthalpy = H2
                    Dim comp As BaseClasses.Compound
                    Dim i As Integer = 0
                    For Each comp In .Phases(0).Compounds.Values
                        comp.MoleFraction = msin.Phases(0).Compounds(comp.Name).MoleFraction
                        comp.MassFraction = msin.Phases(0).Compounds(comp.Name).MassFraction
                        i += 1
                    Next
                    'every mode passes on the flow it is given at steady state; a positive displacement
                    'machine sets the flow of its line in dynamics only
                    If CalcMode = CalculationMode.PositiveDisplacement AndAlso msin.Phases(0).Properties.massflow.GetValueOrDefault <= 0.0 Then
                        .Phases(0).Properties.massflow = DeliveredMassFlow
                    Else
                        .Phases(0).Properties.massflow = msin.Phases(0).Properties.massflow.GetValueOrDefault
                    End If
                    .DefinedFlow = FlowSpec.Mass
                    .SpecType = Interfaces.Enums.StreamSpec.Pressure_and_Enthalpy
                End With

            Else

                AppendDebugLine("Calculation finished successfully.")

            End If

            IObj?.Close()

        End Sub

        ''' <summary>Resets the outlet material stream and connected energy stream to an uncalculated state.</summary>
        Public Overrides Sub DeCalculate()

            If Me.GraphicObject.OutputConnectors(0).IsAttached Then

                'Zerar valores da corrente de materia conectada a jusante
                With Me.GetOutletMaterialStream(0)
                    .Phases(0).Properties.temperature = Nothing
                    .Phases(0).Properties.pressure = Nothing
                    .Phases(0).Properties.molarfraction = 1
                    .Phases(0).Properties.massfraction = 1
                    .Phases(0).Properties.enthalpy = Nothing
                    Dim comp As BaseClasses.Compound
                    Dim i As Integer = 0
                    For Each comp In .Phases(0).Compounds.Values
                        comp.MoleFraction = 0
                        comp.MassFraction = 0
                        i += 1
                    Next
                    .Phases(0).Properties.massflow = Nothing
                    .Phases(0).Properties.molarflow = Nothing
                    .GraphicObject.Calculated = False
                End With

            End If

            'energy stream - update energy flow value (kW)
            If Me.GraphicObject.EnergyConnector.IsAttached Then
                With Me.GetEnergyStream
                    .EnergyFlow = Nothing
                    .GraphicObject.Calculated = False
                End With
            End If

        End Sub

        ''' <summary>Returns the value of the specified property, converted to the given unit system.</summary>
        ''' <param name="prop">The property identifier string (e.g. "PROP_PU_0").</param>
        ''' <param name="su">The unit system to convert the value into. Defaults to SI if <c>Nothing</c>.</param>
        ''' <returns>The converted property value as an <see cref="Object"/>.</returns>
        Public Overrides Function GetPropertyValue(ByVal prop As String, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As Object

            Dim val0 As Object = MyBase.GetPropertyValue(prop, su)

            If Not val0 Is Nothing Then
                Return val0
            Else


                If su Is Nothing Then su = New SystemsOfUnits.SI
                Dim cv As New SystemsOfUnits.Converter
                Dim value As Double = 0
                Dim propidx As Integer = Convert.ToInt32(prop.Split("_")(2))

                Select Case propidx

                    Case 0
                        'PROP_PU_0	Pressure Increase (Head)
                        value = SystemsOfUnits.Converter.ConvertFromSI(su.deltaP, Me.DeltaP.GetValueOrDefault)
                    Case 1
                        'PROP_PU_1(Efficiency)
                        value = Me.Eficiencia.GetValueOrDefault
                    Case 2
                        'PROP_PU_2(Delta - T)
                        value = SystemsOfUnits.Converter.ConvertFromSI(su.deltaT, Me.DeltaT.GetValueOrDefault)
                    Case 3
                        'PROP_PU_3	Power Required
                        value = SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ.GetValueOrDefault)
                    Case 4
                        value = SystemsOfUnits.Converter.ConvertFromSI(su.distance, Me.NPSH.GetValueOrDefault)
                    Case 5
                        value = Pout.ConvertFromSI(su.pressure)
                    Case 6
                        value = Head.ConvertFromSI(su.distance)
                    Case 7
                        value = NPSH.GetValueOrDefault.ConvertFromSI(su.distance)
                    Case 8
                        'PROP_PU_8 (Operating Speed)
                        value = EffectiveSpeed
                    Case 9
                        'PROP_PU_9 (Displacement per revolution)
                        value = Displacement.ConvertFromSI(su.volume)
                    Case 10
                        'PROP_PU_10 (Volumetric Efficiency)
                        value = VolumetricEfficiency
                    Case 11
                        'PROP_PU_11 (Relief Pressure)
                        value = ReliefPressure.ConvertFromSI(su.pressure)
                    Case 12
                        'PROP_PU_12 (Delivered Volumetric Flow)
                        value = DeliveredVolumetricFlow.ConvertFromSI(su.volumetricFlow)
                End Select

                Return value

            End If

        End Function

        ''' <summary>Returns all property identifiers supported by this pump for the given property type.</summary>
        ''' <param name="proptype">The category of properties to retrieve.</param>
        ''' <returns>An array of property identifier strings.</returns>
        Public Overloads Overrides Function GetProperties(ByVal proptype As Interfaces.Enums.PropertyType) As String()
            Dim i As Integer = 0
            Dim proplist As New ArrayList
            Dim basecol = MyBase.GetProperties(proptype)
            If basecol.Length > 0 Then proplist.AddRange(basecol)
            'a property is only writable when the active calculation mode reads it. Every other one
            'is overwritten by Calculate, so accepting a value for it would be silently ignored.
            Dim writable As New List(Of Integer)
            Select Case CalcMode
                Case CalculationMode.Delta_P
                    writable.AddRange(New Integer() {0, 1})
                Case CalculationMode.OutletPressure
                    writable.AddRange(New Integer() {1, 5})
                Case CalculationMode.Power
                    writable.AddRange(New Integer() {1, 3})
                Case CalculationMode.EnergyStream
                    'the power is read from the energy stream on inlet port 1, the same one
                    'Calculate resolves through GetInletEnergyStream, when it is connected.
                    writable.Add(1)
                    If GraphicObject Is Nothing OrElse GraphicObject.InputConnectors.Count < 2 OrElse
                       Not GraphicObject.InputConnectors(1).IsAttached Then writable.Add(3)
                Case CalculationMode.Curves
                    'the operating point comes from the curves, the inlet flow rate and the speed the
                    'curves get scaled to, so the efficiency only remains a spec while there is no
                    'efficiency curve to read it from.
                    If Not PumpCurveSet.CurveEfficiency.Enabled Then writable.Add(1)
                    writable.Add(8)
                Case CalculationMode.PositiveDisplacement
                    'the flow comes from the displacement and the speed, and the system gives
                    'the discharge pressure; the delivered flow is a result, not a spec
                    writable.AddRange(New Integer() {1, 5, 8, 9, 10, 11})
            End Select
            Select Case proptype
                Case PropertyType.RO
                    For i = 0 To 12
                        If Not writable.Contains(i) Then proplist.Add("PROP_PU_" + CStr(i))
                    Next
                Case PropertyType.RW, PropertyType.WR
                    For Each i In writable
                        proplist.Add("PROP_PU_" + CStr(i))
                    Next
                Case PropertyType.ALL
                    For i = 0 To 12
                        proplist.Add("PROP_PU_" + CStr(i))
                    Next
            End Select
            Return proplist.ToArray(GetType(System.String))
        End Function

        ''' <summary>Sets the value of the specified property, converting from the given unit system to SI.</summary>
        ''' <param name="prop">The property identifier string (e.g. "PROP_PU_0").</param>
        ''' <param name="propval">The new value to assign, expressed in the units of <paramref name="su"/>.</param>
        ''' <param name="su">The unit system of the supplied value. Defaults to SI if <c>Nothing</c>.</param>
        ''' <returns><c>True</c> if the property was set successfully.</returns>
        Public Overrides Function SetPropertyValue(ByVal prop As String, ByVal propval As Object, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As Boolean

            If MyBase.SetPropertyValue(prop, propval, su) Then Return True

            If su Is Nothing Then su = New SystemsOfUnits.SI
            Dim cv As New SystemsOfUnits.Converter
            Dim propidx As Integer = Convert.ToInt32(prop.Split("_")(2))

            Select Case propidx
                Case 0
                    'PROP_PU_0	Pressure Increase (Head)
                    Me.DeltaP = SystemsOfUnits.Converter.ConvertToSI(su.deltaP, propval)
                Case 1
                    'PROP_PU_1(Efficiency)
                    Me.Eficiencia = propval
                Case 3
                    Me.DeltaQ = SystemsOfUnits.Converter.ConvertToSI(su.heatflow, propval)
                Case 5
                    Me.Pout = SystemsOfUnits.Converter.ConvertToSI(su.pressure, propval)
                Case 8
                    'PROP_PU_8 (Operating Speed)
                    Me.OperatingSpeed = propval
                Case 9
                    'PROP_PU_9 (Displacement per revolution)
                    Me.Displacement = SystemsOfUnits.Converter.ConvertToSI(su.volume, propval)
                Case 10
                    'PROP_PU_10 (Volumetric Efficiency)
                    Me.VolumetricEfficiency = propval
                Case 11
                    'PROP_PU_11 (Relief Pressure)
                    Me.ReliefPressure = SystemsOfUnits.Converter.ConvertToSI(su.pressure, propval)
            End Select
            Return 1
        End Function

        ''' <summary>Returns the display unit string for the specified property.</summary>
        ''' <param name="prop">The property identifier string (e.g. "PROP_PU_0").</param>
        ''' <param name="su">The unit system to retrieve units from. Defaults to SI if <c>Nothing</c>.</param>
        ''' <returns>A unit string such as "Pa", "kW", or an empty string for dimensionless properties.</returns>
        Public Overrides Function GetPropertyUnit(ByVal prop As String, Optional ByVal su As Interfaces.IUnitsOfMeasure = Nothing) As String
            Dim u0 As String = MyBase.GetPropertyUnit(prop, su)

            If u0 <> "NF" Then
                Return u0
            Else
                If su Is Nothing Then su = New SystemsOfUnits.SI
                Dim cv As New SystemsOfUnits.Converter
                Dim value As String = ""
                Dim propidx As Integer = Convert.ToInt32(prop.Split("_")(2))

                Select Case propidx

                    Case 0
                        'PROP_PU_0	Pressure Increase (Head)
                        value = su.deltaP
                    Case 1
                        'PROP_PU_1(Efficiency)
                        value = "%"
                    Case 2
                        'PROP_PU_2(Delta - T)
                        value = su.deltaT
                    Case 3
                        'PROP_PU_3	Power Required
                        value = su.heatflow
                    Case 4
                        value = su.distance
                    Case 5
                        value = su.pressure
                    Case 6
                        value = su.distance
                    Case 7
                        value = su.distance
                    Case 8
                        value = "rpm"
                    Case 9
                        value = su.volume
                    Case 10
                        value = "%"
                    Case 11
                        value = su.pressure
                    Case 12
                        value = su.volumetricFlow
                End Select

                Return value
            End If
        End Function

        ''' <summary>Returns the raw bytes of the pump icon image for serialization or transfer purposes.</summary>
        ''' <returns>A byte array containing the PNG image data for the pump icon.</returns>
        Public Overrides Function GetIconBitmapBytes() As Byte()

            Return GetBytesFromResource("DWSIM.UnitOperations.pump.png")

        End Function

        ''' <summary>Returns the localized description string for the pump unit operation.</summary>
        ''' <returns>A translated description string identifying this unit operation type.</returns>
        Public Overrides Function GetDisplayDescription() As String
            Return ResMan.GetLocalString("PUMP_Desc")
        End Function

        ''' <summary>Returns the localized display name for the pump unit operation.</summary>
        ''' <returns>A translated name string for this unit operation type.</returns>
        Public Overrides Function GetDisplayName() As String
            Return ResMan.GetLocalString("PUMP_Name")
        End Function

        ''' <summary>Gets a value indicating that this pump unit operation is compatible with the DWSIM mobile platform.</summary>
        Public Overrides ReadOnly Property MobileCompatible As Boolean
            Get
                Return True
            End Get
        End Property

        ''' <summary>Generates a plain-text results report for this pump, including inlet conditions and calculated results.</summary>
        ''' <param name="su">The unit system used for formatting output values.</param>
        ''' <param name="ci">The culture info used for number formatting.</param>
        ''' <param name="numberformat">A .NET numeric format string (e.g. "G6") applied to output values.</param>
        ''' <returns>A formatted multi-line string report.</returns>
        Public Overrides Function GetReport(su As IUnitsOfMeasure, ci As Globalization.CultureInfo, numberformat As String) As String

            Dim str As New Text.StringBuilder

            Dim istr, ostr As MaterialStream
            istr = Me.GetInletMaterialStream(0)
            ostr = Me.GetOutletMaterialStream(0)

            istr.PropertyPackage.CurrentMaterialStream = istr

            str.AppendLine("Pump: " & Me.GraphicObject.Tag)
            str.AppendLine(L10n.T("Property Package: {0}", Me.PropertyPackage.ComponentName))
            str.AppendLine()
            str.AppendLine(L10n.T("Inlet conditions"))
            str.AppendLine()
            str.AppendLine("    Temperature: " & SystemsOfUnits.Converter.ConvertFromSI(su.temperature, istr.Phases(0).Properties.temperature.GetValueOrDefault).ToString(numberformat, ci) & " " & su.temperature)
            str.AppendLine("    Pressure: " & SystemsOfUnits.Converter.ConvertFromSI(su.pressure, istr.Phases(0).Properties.pressure.GetValueOrDefault).ToString(numberformat, ci) & " " & su.pressure)
            str.AppendLine(("    " & L10n.T("Mass flow: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.massflow, istr.Phases(0).Properties.massflow.GetValueOrDefault).ToString(numberformat, ci), su.massflow)))
            str.AppendLine(("    " & L10n.T("Volumetric flow: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.volumetricFlow, istr.Phases(0).Properties.volumetric_flow.GetValueOrDefault).ToString(numberformat, ci), su.volumetricFlow)))
            str.AppendLine(("    " & L10n.T("Vapor fraction: {0}", istr.Phases(2).Properties.molarfraction.GetValueOrDefault.ToString(numberformat, ci))))
            str.AppendLine("    Compounds: " & istr.PropertyPackage.RET_VNAMES.ToArrayString)
            str.AppendLine(("    " & L10n.T("Molar composition: {0}", istr.PropertyPackage.RET_VMOL(PropertyPackages.Phase.Mixture).ToArrayString(ci))))
            str.AppendLine()
            str.AppendLine(L10n.T("Calculation parameters"))
            str.AppendLine()
            str.AppendLine(("    " & L10n.T("Calculation mode: {0}", CalcMode.ToString)))
            Select Case Me.CalcMode
                Case CalculationMode.Delta_P
                    str.AppendLine(("    " & L10n.T("Pressure increase: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.deltaP, Me.DeltaP).ToString(numberformat, ci), su.deltaP)))
                Case CalculationMode.OutletPressure
                    str.AppendLine(("    " & L10n.T("Outlet pressure: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.Pout).ToString(numberformat, ci), su.pressure)))
                Case CalculationMode.Power
                    str.AppendLine("    Power: " & SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ).ToString(numberformat, ci) & " " & su.heatflow)
                Case CalculationMode.Curves
                    str.AppendLine(("    " & L10n.T("Operating speed: {0} rpm", EffectiveSpeed.ToString(numberformat, ci))))
                    Dim measured = MeasuredCurveSets()
                    If measured.Count = 1 Then
                        str.AppendLine(("    " & L10n.T("Curves measured at: {0} rpm", measured(0).Key.ToString(numberformat, ci))))
                    Else
                        str.AppendLine(("    " & L10n.T("Curves measured at: {0} rpm", String.Join(", ", measured.Select(Function(kvp) kvp.Key.ToString(numberformat, ci))))))
                    End If
            End Select
            str.AppendLine("    Efficiency: " & Me.Eficiencia.GetValueOrDefault.ToString(numberformat, ci))
            str.AppendLine()
            str.AppendLine("Results")
            str.AppendLine()
            Select Case Me.CalcMode
                Case CalculationMode.Delta_P
                    str.AppendLine(("    " & L10n.T("Outlet pressure: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.Pout).ToString(numberformat, ci), su.pressure)))
                    str.AppendLine("    Power: " & SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ).ToString(numberformat, ci) & " " & su.heatflow)
                Case CalculationMode.OutletPressure
                    str.AppendLine(("    " & L10n.T("Pressure increase: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.deltaP, Me.DeltaP).ToString(numberformat, ci), su.deltaP)))
                    str.AppendLine("    Power: " & SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ).ToString(numberformat, ci) & " " & su.heatflow)
                Case CalculationMode.Power
                    str.AppendLine(("    " & L10n.T("Outlet pressure: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.Pout).ToString(numberformat, ci), su.pressure)))
                    str.AppendLine(("    " & L10n.T("Pressure increase: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.deltaP, Me.DeltaP).ToString(numberformat, ci), su.deltaP)))
                Case CalculationMode.Curves
                    str.AppendLine(("    " & L10n.T("Outlet pressure: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.pressure, Me.Pout).ToString(numberformat, ci), su.pressure)))
                    str.AppendLine("    Power: " & SystemsOfUnits.Converter.ConvertFromSI(su.heatflow, Me.DeltaQ).ToString(numberformat, ci) & " " & su.heatflow)
                    str.AppendLine(("    " & L10n.T("Required NPSH: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.distance, Me.CurveNPSHr).ToString(numberformat, ci), su.distance)))
            End Select
            str.AppendLine(("    " & L10n.T("Temperature increase: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.deltaT, Me.DeltaT).ToString(numberformat, ci), su.deltaT)))
            str.AppendLine(("    " & L10n.T("Available NPSH: {0} {1}", SystemsOfUnits.Converter.ConvertFromSI(su.distance, Me.NPSH).ToString(numberformat, ci), su.distance)))
            str.AppendLine("    Head: " & SystemsOfUnits.Converter.ConvertFromSI(su.distance, Me.Head).ToString(numberformat, ci) & " " & su.distance)

            Return str.ToString

        End Function

        ''' <summary>
        ''' Generates a structured report for this pump as a list of typed report items,
        ''' suitable for rendering in tabular or hierarchical UI components.
        ''' </summary>
        ''' <returns>A list of <see cref="Tuple(Of ReportItemType, String())"/> report items.</returns>
        Public Overrides Function GetStructuredReport() As List(Of Tuple(Of ReportItemType, String()))

            Dim su As IUnitsOfMeasure = GetFlowsheet().FlowsheetOptions.SelectedUnitSystem
            Dim nf = GetFlowsheet().FlowsheetOptions.NumberFormat

            Dim list As New List(Of Tuple(Of ReportItemType, String()))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {L10n.T("Results Report for Adiabatic Pump '{0}'", Me.GraphicObject?.Tag)}))
            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.SingleColumn, New String() {L10n.T("Calculated successfully on {0}", LastUpdated.ToString)}))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {L10n.T("Calculation Parameters")}))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.DoubleColumn,
                    New String() {L10n.T("Calculation Mode"),
                    CalcMode.ToString}))

            Select Case CalcMode
                Case CalculationMode.Delta_P
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Pressure Increase"),
                            Me.DeltaP.GetValueOrDefault.ConvertFromSI(su.deltaP).ToString(nf),
                            su.deltaP}))
                Case CalculationMode.OutletPressure
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Pressure"),
                            Me.Pout.ConvertFromSI(su.pressure).ToString(nf),
                            su.pressure}))
                Case CalculationMode.EnergyStream
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Power Required"),
                            Me.DeltaQ.GetValueOrDefault.ConvertFromSI(su.heatflow).ToString(nf),
                            su.heatflow}))
            End Select

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Adiabatic Efficiency"),
                            Me.Eficiencia.GetValueOrDefault.ToString(nf),
                            "%"}))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.Label, New String() {"Results"}))

            Select Case CalcMode
                Case CalculationMode.Delta_P
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Pressure"),
                            Me.Pout.ConvertFromSI(su.pressure).ToString(nf),
                            su.pressure}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Power Required"),
                            Me.DeltaQ.GetValueOrDefault.ConvertFromSI(su.heatflow).ToString(nf),
                            su.heatflow}))
                Case CalculationMode.OutletPressure
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Pressure Increase"),
                            Me.DeltaP.GetValueOrDefault.ConvertFromSI(su.deltaP).ToString(nf),
                            su.deltaP}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Power Required"),
                            Me.DeltaQ.GetValueOrDefault.ConvertFromSI(su.heatflow).ToString(nf),
                            su.heatflow}))
                Case CalculationMode.EnergyStream
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Outlet Pressure"),
                            Me.Pout.ConvertFromSI(su.pressure).ToString(nf),
                            su.pressure}))
                    list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Pressure Increase"),
                            Me.DeltaP.GetValueOrDefault.ConvertFromSI(su.deltaP).ToString(nf),
                            su.deltaP}))
            End Select

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Temperature Change"),
                            Me.DeltaT.GetValueOrDefault.ConvertFromSI(su.deltaT).ToString(nf),
                            su.deltaT}))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {L10n.T("Available NPSH"),
                            NPSH.GetValueOrDefault.ConvertFromSI(su.distance).ToString(nf),
                            su.distance}))

            list.Add(New Tuple(Of ReportItemType, String())(ReportItemType.TripleColumn,
                            New String() {"Head",
                            Me.Head.ConvertFromSI(su.distance).ToString(nf),
                            su.distance}))
            Return list

        End Function

        ''' <summary>Returns a user-friendly description for a named pump property, used in property grids and tooltips.</summary>
        ''' <param name="p">The display name of the property (e.g. "Calculation Mode", "Pressure Increase").</param>
        ''' <returns>A descriptive string explaining the property and when it is required.</returns>
        Public Overrides Function GetPropertyDescription(p As String) As String
            If p.Equals("Calculation Mode") Then
                Return L10n.T("Select the calculation mode of the pump. This will define which variables you need to specify.")
            ElseIf p.Equals("Pressure Increase") Then
                Return L10n.T("If you chose 'Pressure Increase' as the calculation mode, enter the desired value. If you chose a different calculation mode, this parameter will be calculated.")
            ElseIf p.Equals("Outlet Pressure") Then
                Return L10n.T("If you chose 'Outlet Pressure' as the calculation mode, enter the desired value. If you chose a different calculation mode, this parameter will be calculated.")
            ElseIf p.Equals("Power") Then
                Return L10n.T("If you chose 'Power' as the calculation mode, enter the desired value.")
            ElseIf p.Equals("Efficiency (%)") Then
                Return L10n.T("Enter the desired efficiency of the pumping process. This defines how much energy flow is actually added or removed to/from the inlet stream.")
            Else
                Return p
            End If
        End Function


        ''' <summary>Chart names the PFD chart object can embed: the performance curves of every measured speed with the operating point.</summary>
        Public Overrides Function GetChartModelNames() As List(Of String)
            If CalcMode <> CalculationMode.Curves Then Return New List(Of String)()
            Return New List(Of String)({"Head Curve", "Efficiency Curve", "Power Curve", "NPSHr Curve"})
        End Function

        ''' <summary>Builds an OxyPlot model of one curve kind, one series per measured speed, in the flowsheet's units, with the operating point marked.</summary>
        Public Overrides Function GetChartModel(name As String) As Object

            Dim sets = MeasuredCurveSets()
            If sets Is Nothing OrElse sets.Count = 0 Then Return Nothing

            Dim su = FlowSheet.FlowsheetOptions.SelectedUnitSystem
            Dim flowunit As String = su.volumetricFlow
            Dim yunitDisplay As String
            Dim yLabel As String
            Dim opY As Double
            Select Case name
                Case "Head Curve"
                    yunitDisplay = su.distance : yLabel = "Head" : opY = CurveHead
                Case "Efficiency Curve"
                    yunitDisplay = "%" : yLabel = "Efficiency" : opY = CurveEff
                Case "Power Curve"
                    yunitDisplay = su.heatflow : yLabel = "Power" : opY = CurvePower
                Case "NPSHr Curve"
                    yunitDisplay = su.distance : yLabel = "NPSHr" : opY = CurveNPSHr
                Case Else
                    Return Nothing
            End Select

            Dim model = New OxyPlot.PlotModel() With {.Subtitle = name, .Title = GraphicObject.Tag}
            model.TitleFontSize = 11
            model.SubtitleFontSize = 10
            model.LegendFontSize = 9
            model.LegendPlacement = OxyPlot.LegendPlacement.Outside
            model.LegendOrientation = OxyPlot.LegendOrientation.Horizontal
            model.LegendPosition = OxyPlot.LegendPosition.BottomCenter
            model.TitleHorizontalAlignment = OxyPlot.TitleHorizontalAlignment.CenteredWithinView
            model.Axes.Add(New OxyPlot.Axes.LinearAxis() With {
                .MajorGridlineStyle = OxyPlot.LineStyle.Dash,
                .MinorGridlineStyle = OxyPlot.LineStyle.Dot,
                .Position = OxyPlot.Axes.AxisPosition.Bottom,
                .FontSize = 10,
                .Title = "Flow (" + flowunit + ")"
            })
            model.Axes.Add(New OxyPlot.Axes.LinearAxis() With {
                .MajorGridlineStyle = OxyPlot.LineStyle.Dash,
                .MinorGridlineStyle = OxyPlot.LineStyle.Dot,
                .Position = OxyPlot.Axes.AxisPosition.Left,
                .FontSize = 10,
                .Title = yLabel + " (" + yunitDisplay + ")"
            })

            Dim colors = {OxyPlot.OxyColors.Red, OxyPlot.OxyColors.Blue, OxyPlot.OxyColors.Green, OxyPlot.OxyColors.Orange, OxyPlot.OxyColors.Purple, OxyPlot.OxyColors.Brown}
            Dim added As Integer = 0
            For s = 0 To sets.Count - 1
                Dim cset = sets(s).Value
                Dim curve As PumpOps.Curve
                Select Case name
                    Case "Head Curve" : curve = cset.CurveHead
                    Case "Efficiency Curve" : curve = cset.CurveEfficiency
                    Case "Power Curve" : curve = cset.CurvePower
                    Case Else : curve = cset.CurveNPSHr
                End Select
                If curve Is Nothing OrElse Not curve.Enabled OrElse curve.X Is Nothing OrElse curve.X.Count = 0 Then Continue For
                Dim ls As New OxyPlot.Series.LineSeries() With {
                    .Title = sets(s).Key.ToString("F0") + " rpm",
                    .StrokeThickness = 1.5,
                    .Color = colors(added Mod colors.Length),
                    .MarkerType = OxyPlot.MarkerType.Circle,
                    .MarkerSize = 3,
                    .MarkerFill = colors(added Mod colors.Length)
                }
                For i = 0 To Math.Min(curve.X.Count, curve.Y.Count) - 1
                    Dim xv = DWSIM.SharedClasses.SystemsOfUnits.Converter.ConvertFromSI(flowunit, DWSIM.SharedClasses.SystemsOfUnits.Converter.ConvertToSI(curve.xunit, curve.X(i)))
                    Dim yv As Double
                    If name = "Efficiency Curve" Then
                        yv = If(curve.yunit = "%", curve.Y(i), curve.Y(i) * 100.0)
                    Else
                        yv = DWSIM.SharedClasses.SystemsOfUnits.Converter.ConvertFromSI(yunitDisplay, DWSIM.SharedClasses.SystemsOfUnits.Converter.ConvertToSI(curve.yunit, curve.Y(i)))
                    End If
                    If Not Double.IsNaN(xv) AndAlso Not Double.IsNaN(yv) Then ls.Points.Add(New OxyPlot.DataPoint(xv, yv))
                Next
                model.Series.Add(ls)
                added += 1
            Next
            If added = 0 Then Return Nothing

            If CurveFlow > 0.0 AndAlso Not Double.IsNaN(opY) Then
                Dim op As New OxyPlot.Series.ScatterSeries() With {
                    .Title = "Operating point",
                    .MarkerType = OxyPlot.MarkerType.Diamond,
                    .MarkerSize = 6,
                    .MarkerFill = OxyPlot.OxyColors.Black
                }
                Dim opX = DWSIM.SharedClasses.SystemsOfUnits.Converter.ConvertFromSI(flowunit, CurveFlow)
                Dim opYd = If(name = "Efficiency Curve", opY, DWSIM.SharedClasses.SystemsOfUnits.Converter.ConvertFromSI(yunitDisplay, opY))
                op.Points.Add(New OxyPlot.Series.ScatterPoint(opX, opYd))
                model.Series.Add(op)
            End If

            Return model

        End Function

    End Class

End Namespace

