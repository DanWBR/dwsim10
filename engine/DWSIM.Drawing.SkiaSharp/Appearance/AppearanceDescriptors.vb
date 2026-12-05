'    Appearance properties of flowsheet graphic objects, shared by the classic and the cross-platform editors
'    Copyright 2026 Daniel Wagner Oliveira de Medeiros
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

Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Reflection
Imports DWSIM.Drawing.SkiaSharp.GraphicObjects
Imports DWSIM.Interfaces
Imports DWSIM.Interfaces.Enums.GraphicObjects
Imports DWSIM.Localization

Namespace Appearance

    ''' <summary>Section of the appearance editor a property is shown in, in display order.</summary>
    Public Enum AppearanceGroup
        Line = 0
        Fill = 1
        Text = 2
        ShapeAndSize = 3
        Orientation = 4
        Position = 5
    End Enum

    ''' <summary>How a property is stored and therefore which control edits it.</summary>
    Public Enum AppearancePropertyKind
        ''' <summary>SkiaSharp.SKColor.</summary>
        Color
        [Boolean]
        [Double]
        [Integer]
        ''' <summary>An enumeration; the choices are in <see cref="AppearancePropertyDescriptor.Options"/>.</summary>
        [Enum]
        Text
    End Enum

    ''' <summary>The kind of graphic object, which decides the properties the editor shows.</summary>
    Public Enum AppearanceTarget
        ''' <summary>Unit operations, streams, logical blocks, controllers and indicators.</summary>
        FlowsheetObject
        Text
        Rectangle
        Table
        Button
        ''' <summary>Charts and animations: size, rotation and position.</summary>
        Other
        ''' <summary>Pictures added to the flowsheet.</summary>
        Picture
        ''' <summary>Formatted (HTML) text.</summary>
        FormattedText
        ''' <summary>Floating property tables, which size themselves: position only.</summary>
        FloatingTable
    End Enum

    ''' <summary>
    ''' One editable appearance property of a graphic object: the name of the .NET property, how it is
    ''' shown and explained, its limits, and the objects it applies to. Getting and setting go through
    ''' the descriptor so the side effects (a color that only shows with custom colors on, a locked
    ''' position) are handled the same way in both user interfaces.
    ''' </summary>
    Public NotInheritable Class AppearancePropertyDescriptor

        ''' <summary>Name of the .NET property on the graphic object.</summary>
        Public ReadOnly Property Key As String
        Public ReadOnly Property DisplayName As String
        Public ReadOnly Property Group As AppearanceGroup
        Public ReadOnly Property Kind As AppearancePropertyKind
        ''' <summary>Plain-language explanation shown as tooltip and help text.</summary>
        Public ReadOnly Property Help As String
        Public ReadOnly Property Minimum As Double
        Public ReadOnly Property Maximum As Double
        ''' <summary>Decimal places shown for a Double.</summary>
        Public ReadOnly Property DecimalPlaces As Integer
        ''' <summary>Values offered as one-click choices (rotation: 0, 90, 180, 270).</summary>
        Public ReadOnly Property Presets As Double()
        ''' <summary>For an Enum: each value with the text shown for it.</summary>
        Public ReadOnly Property Options As List(Of KeyValuePair(Of Object, String))
        ''' <summary>True for X and Y, which cannot be changed while the position is locked.</summary>
        Public ReadOnly Property IsPosition As Boolean
        ''' <summary>True when "Reset to defaults" copies the value from a new object of the same type.</summary>
        Public ReadOnly Property IncludeInReset As Boolean
        ''' <summary>Text edited over several lines.</summary>
        Public ReadOnly Property Multiline As Boolean

        Private ReadOnly _targets As AppearanceTarget()

        Friend Sub New(key As String, displayName As String, group As AppearanceGroup, kind As AppearancePropertyKind,
                       help As String, targets As AppearanceTarget(),
                       Optional minimum As Double = 0.0, Optional maximum As Double = 0.0,
                       Optional decimalPlaces As Integer = 0, Optional presets As Double() = Nothing,
                       Optional options As List(Of KeyValuePair(Of Object, String)) = Nothing,
                       Optional isPosition As Boolean = False, Optional includeInReset As Boolean = True,
                       Optional multiline As Boolean = False)
            Me.Key = key
            Me.DisplayName = displayName
            Me.Group = group
            Me.Kind = kind
            Me.Help = If(help, "")
            _targets = targets
            Me.Minimum = minimum
            Me.Maximum = maximum
            Me.DecimalPlaces = decimalPlaces
            Me.Presets = If(presets, New Double() {})
            Me.Options = If(options, New List(Of KeyValuePair(Of Object, String)))
            Me.IsPosition = isPosition
            Me.IncludeInReset = includeInReset
            Me.Multiline = multiline
        End Sub

        Private Function GetInfo(gobj As IGraphicObject) As PropertyInfo
            If gobj Is Nothing Then Return Nothing
            Dim info = gobj.GetType().GetProperty(Key, BindingFlags.Public Or BindingFlags.Instance)
            If info Is Nothing OrElse Not info.CanRead OrElse Not info.CanWrite Then Return Nothing
            Return info
        End Function

        ''' <summary>True when the object is of a kind this property is shown for and has the property.</summary>
        Public Function AppliesTo(gobj As IGraphicObject) As Boolean
            If gobj Is Nothing OrElse gobj.IsConnector Then Return False
            If Not _targets.Contains(AppearanceDescriptors.GetTarget(gobj)) Then Return False
            Return GetInfo(gobj) IsNot Nothing
        End Function

        ''' <summary>The current value: SKColor, Boolean, Double, Integer, the enum value, or String.</summary>
        Public Function GetValue(gobj As IGraphicObject) As Object
            Dim info = GetInfo(gobj)
            If info Is Nothing Then Return Nothing
            Dim raw = info.GetValue(gobj)
            Select Case Kind
                Case AppearancePropertyKind.Double
                    Return Convert.ToDouble(raw, CultureInfo.InvariantCulture)
                Case AppearancePropertyKind.Integer
                    Return CInt(Math.Round(Convert.ToDouble(raw, CultureInfo.InvariantCulture)))
                Case AppearancePropertyKind.Text
                    Return If(raw, "").ToString()
                Case Else
                    Return raw
            End Select
        End Function

        ''' <summary>
        ''' Writes a value. Numbers are clamped to the limits and converted to the property's own type.
        ''' A line color turns custom colors on, since the calculation status colors overwrite it otherwise.
        ''' X and Y are left alone while the object's position is locked. Returns True when the object changed.
        ''' </summary>
        Public Function SetValue(gobj As IGraphicObject, value As Object) As Boolean

            Dim info = GetInfo(gobj)
            If info Is Nothing OrElse value Is Nothing Then Return False
            If IsPosition AndAlso gobj.PositionLocked Then Return False

            Dim converted As Object
            Select Case Kind
                Case AppearancePropertyKind.Color
                    If TypeOf value Is SKColor Then
                        converted = value
                    Else
                        Dim c As SKColor
                        If Not SKColor.TryParse(value.ToString(), c) Then Return False
                        converted = c
                    End If
                Case AppearancePropertyKind.Boolean
                    converted = Convert.ToBoolean(value, CultureInfo.InvariantCulture)
                Case AppearancePropertyKind.Double, AppearancePropertyKind.Integer
                    Dim d = AppearanceDescriptors.ParseNumber(value)
                    If Not d.HasValue Then Return False
                    Dim v = d.Value
                    If Maximum > Minimum Then v = Math.Max(Minimum, Math.Min(Maximum, v))
                    If Kind = AppearancePropertyKind.Integer Then v = Math.Round(v)
                    converted = Convert.ChangeType(v, info.PropertyType, CultureInfo.InvariantCulture)
                Case AppearancePropertyKind.Enum
                    If value.GetType() Is info.PropertyType Then
                        converted = value
                    ElseIf TypeOf value Is String Then
                        converted = [Enum].Parse(info.PropertyType, value.ToString())
                    Else
                        converted = [Enum].ToObject(info.PropertyType, value)
                    End If
                Case Else
                    converted = value.ToString()
            End Select

            ' a picture that keeps its proportions takes the other dimension along, at the ratio it has now
            Dim keepRatio = (Key = "Width" OrElse Key = "Height") AndAlso TypeOf gobj Is Shapes.EmbeddedImageGraphic AndAlso
                            DirectCast(gobj, Shapes.EmbeddedImageGraphic).KeepAspectRatio AndAlso gobj.Width > 0 AndAlso gobj.Height > 0
            Dim ratio = If(gobj.Width > 0, gobj.Height / CDbl(gobj.Width), 1.0)

            info.SetValue(gobj, converted)

            If keepRatio Then
                If Key = "Width" Then
                    gobj.Height = Math.Max(1, CInt(Math.Round(gobj.Width * ratio)))
                Else
                    gobj.Width = Math.Max(1, CInt(Math.Round(gobj.Height / ratio)))
                End If
            End If

            If Key = "LineColor" AndAlso AppearanceDescriptors.GetTarget(gobj) = AppearanceTarget.FlowsheetObject Then
                Dim ov = gobj.GetType().GetProperty("OverrideColors")
                If ov IsNot Nothing AndAlso ov.CanWrite Then ov.SetValue(gobj, True)
            End If

            Return True

        End Function

        ''' <summary>
        ''' The value shared by every object of the list that has the property, or Nothing when they differ
        ''' (or none has it).
        ''' </summary>
        Public Function GetCommonValue(objects As IEnumerable(Of IGraphicObject)) As Object
            Dim first As Object = Nothing
            Dim found As Boolean = False
            For Each g In objects
                If Not AppliesTo(g) Then Continue For
                Dim v = GetValue(g)
                If Not found Then
                    first = v
                    found = True
                ElseIf Not Object.Equals(v, first) Then
                    Return Nothing
                End If
            Next
            Return first
        End Function

        Public Overrides Function ToString() As String
            Return DisplayName
        End Function

    End Class

    ''' <summary>
    ''' The appearance properties of the flowsheet graphic objects. This table is the single source of the
    ''' classic and the cross-platform appearance editors: a property is added in one place only.
    ''' </summary>
    Public NotInheritable Class AppearanceDescriptors

        Private Sub New()
        End Sub

        Private Shared ReadOnly _all As List(Of AppearancePropertyDescriptor) = Build()

        ''' <summary>Every descriptor, in display order.</summary>
        Public Shared ReadOnly Property All As IReadOnlyList(Of AppearancePropertyDescriptor)
            Get
                Return _all
            End Get
        End Property

        ''' <summary>The descriptors shown for an object, in display order.</summary>
        Public Shared Function ForObject(gobj As IGraphicObject) As List(Of AppearancePropertyDescriptor)
            Return _all.Where(Function(d) d.AppliesTo(gobj)).ToList()
        End Function

        Public Shared Function Find(key As String) As AppearancePropertyDescriptor
            Return _all.FirstOrDefault(Function(d) d.Key = key)
        End Function

        Public Shared Function GroupDisplayName(group As AppearanceGroup) As String
            Select Case group
                Case AppearanceGroup.Line : Return L10n.T("Line")
                Case AppearanceGroup.Fill : Return L10n.T("Fill")
                Case AppearanceGroup.Text : Return L10n.T("Text")
                Case AppearanceGroup.ShapeAndSize : Return L10n.T("Shape and size")
                Case AppearanceGroup.Orientation : Return L10n.T("Orientation")
                Case Else : Return L10n.T("Position")
            End Select
        End Function

        ''' <summary>The kind of graphic object, which decides the properties shown for it.</summary>
        Public Shared Function GetTarget(gobj As IGraphicObject) As AppearanceTarget
            Select Case gobj.ObjectType
                Case ObjectType.GO_Text
                    Return AppearanceTarget.Text
                Case ObjectType.GO_Rectangle
                    Return AppearanceTarget.Rectangle
                Case ObjectType.GO_Table, ObjectType.GO_MasterTable, ObjectType.GO_SpreadsheetTable
                    Return AppearanceTarget.Table
                Case ObjectType.GO_Button
                    Return AppearanceTarget.Button
                Case ObjectType.GO_Image
                    Return AppearanceTarget.Picture
                Case ObjectType.GO_HTMLText, ObjectType.GO_MarkdownText
                    Return AppearanceTarget.FormattedText
                Case ObjectType.GO_FloatingTable
                    Return AppearanceTarget.FloatingTable
                Case ObjectType.GO_Chart, ObjectType.GO_Animation, ObjectType.Nenhum
                    Return AppearanceTarget.Other
                Case Else
                    If TypeOf gobj Is ShapeGraphic Then Return AppearanceTarget.FlowsheetObject
                    Return AppearanceTarget.Other
            End Select
        End Function

        ''' <summary>
        ''' The heading of the editors: the kind of object, and for a picture its size on the flowsheet and the size of
        ''' the picture itself. Several objects give their count and kinds.
        ''' </summary>
        Public Shared Function DescribeObjects(objects As IReadOnlyList(Of IGraphicObject)) As String
            If objects Is Nothing OrElse objects.Count = 0 Then Return ""
            If objects.Count > 1 Then
                Return String.Format("{0} objects: {1}", objects.Count, String.Join(", ", objects.Select(Function(o) TypeName(o)).Distinct()))
            End If
            Dim gobj = objects(0)
            If gobj.ObjectType = ObjectType.GO_Image Then
                Dim img = TryCast(gobj, Shapes.EmbeddedImageGraphic)?.Image
                If img Is Nothing Then Return "Picture (no picture loaded)"
                Return String.Format("Picture, {0} x {1} on the flowsheet; the picture itself is {2} x {3} pixels",
                                     gobj.Width, gobj.Height, img.Width, img.Height)
            End If
            Return TypeName(gobj)
        End Function

        ''' <summary>The kind of object in a few words: "Picture", "Formatted text (HTML)", "Pump" and so on.</summary>
        Public Shared Function TypeName(gobj As IGraphicObject) As String
            If gobj Is Nothing Then Return ""
            Select Case gobj.ObjectType
                Case ObjectType.GO_Image : Return L10n.T("Picture")
                Case ObjectType.GO_HTMLText : Return L10n.T("Formatted text (HTML)")
                Case ObjectType.GO_MarkdownText : Return L10n.T("Markdown text")
                Case ObjectType.GO_Text : Return L10n.T("Text")
                Case ObjectType.GO_Rectangle : Return L10n.T("Rectangle")
                Case ObjectType.GO_Table : Return L10n.T("Property table")
                Case ObjectType.GO_MasterTable : Return L10n.T("Master property table")
                Case ObjectType.GO_SpreadsheetTable : Return L10n.T("Spreadsheet table")
                Case ObjectType.GO_FloatingTable : Return L10n.T("Floating property table")
                Case ObjectType.GO_Chart : Return L10n.T("Chart")
                Case ObjectType.GO_Animation : Return L10n.T("Animation")
                Case ObjectType.GO_Button : Return L10n.T("Button")
            End Select
            Try
                If gobj.Owner IsNot Nothing Then Return gobj.Owner.GetDisplayName()
            Catch
            End Try
            Return gobj.ObjectType.ToString()
        End Function

        ''' <summary>Gives a picture the size of the picture itself. Returns True when the object is a picture.</summary>
        Public Shared Function SetOriginalSize(gobj As IGraphicObject) As Boolean
            Dim img = TryCast(gobj, Shapes.EmbeddedImageGraphic)?.Image
            If img Is Nothing Then Return False
            gobj.Width = img.Width
            gobj.Height = img.Height
            Return True
        End Function

        ''' <summary>
        ''' Copies the values of a new object of the same type into the object, for every property that
        ''' takes part in a reset. Size, position, the lock and the text itself are kept.
        ''' </summary>
        Public Shared Sub ResetToDefaults(gobj As IGraphicObject)
            If gobj Is Nothing Then Return
            Dim fresh As IGraphicObject
            Try
                fresh = DirectCast(Activator.CreateInstance(gobj.GetType()), IGraphicObject)
            Catch
                Return
            End Try
            ' the status colors only come back with custom colors off, so that goes last
            Dim descs = ForObject(gobj).Where(Function(d) d.IncludeInReset).ToList()
            For Each d In descs.Where(Function(x) x.Key <> "OverrideColors")
                Dim info = gobj.GetType().GetProperty(d.Key)
                Try
                    info.SetValue(gobj, info.GetValue(fresh))
                Catch
                End Try
            Next
            Dim ov = descs.FirstOrDefault(Function(x) x.Key = "OverrideColors")
            If ov IsNot Nothing Then
                Dim info = gobj.GetType().GetProperty(ov.Key)
                info.SetValue(gobj, info.GetValue(fresh))
            End If
            Try
                gobj.PositionConnectors()
            Catch
            End Try
        End Sub

        ''' <summary>Reads a number written with either decimal separator.</summary>
        Public Shared Function ParseNumber(value As Object) As Double?
            If value Is Nothing Then Return Nothing
            If TypeOf value Is Double Then Return DirectCast(value, Double)
            If TypeOf value Is Single OrElse TypeOf value Is Integer OrElse TypeOf value Is Decimal OrElse TypeOf value Is Long Then
                Return Convert.ToDouble(value, CultureInfo.InvariantCulture)
            End If
            Dim text = value.ToString().Trim()
            Dim d As Double
            If Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, d) Then Return d
            If Double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, d) Then Return d
            ' a decimal comma typed under a culture that uses the point
            Dim swapped = text.Replace(",", ".")
            If swapped.IndexOf("."c) = swapped.LastIndexOf("."c) AndAlso
               Double.TryParse(swapped, NumberStyles.Float, CultureInfo.InvariantCulture, d) Then Return d
            Return Nothing
        End Function

        ''' <summary>"#AARRGGBB", the form both editors show and parse.</summary>
        Public Shared Function ColorToHex(c As SKColor) As String
            Return String.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", c.Alpha, c.Red, c.Green, c.Blue)
        End Function

        Private Shared Function Build() As List(Of AppearancePropertyDescriptor)

            Dim fo = AppearanceTarget.FlowsheetObject
            Dim txt = AppearanceTarget.Text
            Dim rect = AppearanceTarget.Rectangle
            Dim tbl = AppearanceTarget.Table
            Dim btn = AppearanceTarget.Button
            Dim oth = AppearanceTarget.Other
            Dim pic = AppearanceTarget.Picture
            Dim html = AppearanceTarget.FormattedText
            Dim ftb = AppearanceTarget.FloatingTable

            Dim fontStyles As New List(Of KeyValuePair(Of Object, String)) From {
                New KeyValuePair(Of Object, String)(FontStyle.Regular, L10n.T("Regular")),
                New KeyValuePair(Of Object, String)(FontStyle.Bold, L10n.T("Bold")),
                New KeyValuePair(Of Object, String)(FontStyle.Italic, L10n.T("Italic")),
                New KeyValuePair(Of Object, String)(FontStyle.BoldItalic, L10n.T("Bold italic"))}

            Dim L = AppearanceGroup.Line, F = AppearanceGroup.Fill, T = AppearanceGroup.Text
            Dim S = AppearanceGroup.ShapeAndSize, O = AppearanceGroup.Orientation, P = AppearanceGroup.Position
            Dim kC = AppearancePropertyKind.Color, kB = AppearancePropertyKind.Boolean, kD = AppearancePropertyKind.Double
            Dim kI = AppearancePropertyKind.Integer, kE = AppearancePropertyKind.Enum, kT = AppearancePropertyKind.Text

            Dim list As New List(Of AppearancePropertyDescriptor)

            ' Line
            list.Add(New AppearancePropertyDescriptor("OverrideColors", L10n.T("Use custom colors"), L, kB,
                L10n.T("Use custom colors instead of the calculation status colors. When this is off, the outline follows the status of the object: blue when calculated, red when not calculated or in error, gray when inactive."),
                {fo}))
            list.Add(New AppearancePropertyDescriptor("LineColor", L10n.T("Line color"), L, kC,
                L10n.T("Color of the outline and of the name label. It shows only with custom colors on, so choosing a color turns them on."),
                {fo}))
            list.Add(New AppearancePropertyDescriptor("LineColorDark", L10n.T("Label color (dark theme)"), L, kC,
                L10n.T("Color of the name label when the dark theme is active."),
                {fo}))
            list.Add(New AppearancePropertyDescriptor("BorderColor", L10n.T("Border color"), L, kC,
                L10n.T("Color of the table borders in the light theme."),
                {tbl}))
            list.Add(New AppearancePropertyDescriptor("BorderColorDark", L10n.T("Border color (dark theme)"), L, kC,
                L10n.T("Color of the table borders when the dark theme is active."),
                {tbl}))
            list.Add(New AppearancePropertyDescriptor("LineWidth", L10n.T("Border width"), L, kI,
                L10n.T("Thickness of the border, in pixels."),
                {rect}, 1, 20))
            list.Add(New AppearancePropertyDescriptor("RoundEdges", L10n.T("Rounded corners"), L, kB,
                L10n.T("Draw the rectangle with rounded corners."),
                {rect}))

            ' Fill
            list.Add(New AppearancePropertyDescriptor("GradientMode", L10n.T("Fill with a gradient"), F, kB,
                L10n.T("Fill the rectangle with a vertical gradient between the two gradient colors. When this is off, the fill color is used."),
                {rect}))
            list.Add(New AppearancePropertyDescriptor("FillColor", L10n.T("Fill color"), F, kC,
                L10n.T("Color of the fill when the gradient is off. It is drawn semi-transparent."),
                {rect}))
            list.Add(New AppearancePropertyDescriptor("GradientColor1", L10n.T("Gradient top color"), F, kC,
                L10n.T("Color at the top of the gradient fill."),
                {rect}))
            list.Add(New AppearancePropertyDescriptor("GradientColor2", L10n.T("Gradient bottom color"), F, kC,
                L10n.T("Color at the bottom of the gradient fill. The border is drawn in this color too."),
                {rect}))
            list.Add(New AppearancePropertyDescriptor("Opacity", L10n.T("Opacity"), F, kI,
                L10n.T("Opacity of the gradient fill and of the border, from 0 (transparent) to 255 (opaque)."),
                {rect}, 0, 255))

            ' Text
            list.Add(New AppearancePropertyDescriptor("Text", L10n.T("Text"), T, kT,
                L10n.T("Text shown on the flowsheet."),
                {txt, rect, btn}, includeInReset:=False, multiline:=True))
            list.Add(New AppearancePropertyDescriptor("Color", L10n.T("Text color"), T, kC,
                L10n.T("Color of the text. On a dark background the text is drawn in a light color so it stays readable."),
                {txt, html}))
            list.Add(New AppearancePropertyDescriptor("FontColor", L10n.T("Text color"), T, kC,
                L10n.T("Color of the text written inside the rectangle."),
                {rect}))
            list.Add(New AppearancePropertyDescriptor("TextColor", L10n.T("Text color"), T, kC,
                L10n.T("Color of the table text in the light theme."),
                {tbl}))
            list.Add(New AppearancePropertyDescriptor("TextColorDark", L10n.T("Text color (dark theme)"), T, kC,
                L10n.T("Color of the table text when the dark theme is active."),
                {tbl}))
            list.Add(New AppearancePropertyDescriptor("Size", L10n.T("Font size"), T, kD,
                L10n.T("Size of the text, in points. For formatted text, the size of the text that doesn't have one of its own."),
                {txt, html}, 4, 200, 1))
            list.Add(New AppearancePropertyDescriptor("FontSize", L10n.T("Font size"), T, kD,
                L10n.T("Size of the text, in points. For a flowsheet object this is the size of its name label."),
                {fo, rect, tbl, btn}, 4, 72, 1))
            list.Add(New AppearancePropertyDescriptor("FontStyle", L10n.T("Font style"), T, kE,
                L10n.T("Regular, bold, italic or bold italic text."),
                {fo, txt, tbl, html}, options:=fontStyles))
            list.Add(New AppearancePropertyDescriptor("Padding", L10n.T("Cell padding"), T, kI,
                L10n.T("Space between the text and the cell borders, in pixels."),
                {tbl}, 0, 50))
            list.Add(New AppearancePropertyDescriptor("DrawLabel", L10n.T("Show the name label"), T, kB,
                L10n.T("Write the name of the object below it."),
                {fo}))

            ' Shape and size
            list.Add(New AppearancePropertyDescriptor("Width", L10n.T("Width"), S, kI,
                L10n.T("Width of the object, in pixels."),
                {fo, rect, btn, oth, pic, html}, 1, 10000, includeInReset:=False))
            list.Add(New AppearancePropertyDescriptor("Height", L10n.T("Height"), S, kI,
                L10n.T("Height of the object, in pixels."),
                {fo, rect, btn, oth, pic, html}, 1, 10000, includeInReset:=False))
            list.Add(New AppearancePropertyDescriptor("KeepAspectRatio", L10n.T("Keep proportions"), S, kB,
                L10n.T("Changing the width changes the height too, and the other way round, so the picture keeps its proportions."),
                {pic}, includeInReset:=False))

            ' Orientation
            list.Add(New AppearancePropertyDescriptor("Rotation", L10n.T("Rotation (degrees)"), O, kI,
                L10n.T("Clockwise rotation of the object around its center. Use 0, 90, 180 or 270 for objects connected to streams, so the ports stay on the sides."),
                {fo, txt, oth, pic, html}, 0, 359, presets:=New Double() {0, 90, 180, 270}))
            list.Add(New AppearancePropertyDescriptor("FlippedH", L10n.T("Flip horizontally"), O, kB,
                L10n.T("Mirror the object left to right. On a unit operation the inlets go to the right."),
                {fo, pic}))
            list.Add(New AppearancePropertyDescriptor("FlippedV", L10n.T("Flip vertically"), O, kB,
                L10n.T("Mirror the object top to bottom."),
                {fo, pic}))

            ' Position
            list.Add(New AppearancePropertyDescriptor("X", "X", P, kD,
                L10n.T("Horizontal position of the top left corner, in flowsheet pixels. Panning and zooming the view change it."),
                {fo, txt, rect, tbl, btn, oth, pic, html, ftb}, -1000000, 1000000, isPosition:=True, includeInReset:=False))
            list.Add(New AppearancePropertyDescriptor("Y", "Y", P, kD,
                L10n.T("Vertical position of the top left corner, in flowsheet pixels. Panning and zooming the view change it."),
                {fo, txt, rect, tbl, btn, oth, pic, html, ftb}, -1000000, 1000000, isPosition:=True, includeInReset:=False))
            list.Add(New AppearancePropertyDescriptor("PositionLocked", L10n.T("Lock position"), P, kB,
                L10n.T("Keep the object where it is. Dragging, aligning, snapping to the grid, the automatic layouts and the arrow keys leave it in place. Size, rotation and colors can still be changed."),
                {fo, txt, rect, tbl, btn, oth, pic, html, ftb}, includeInReset:=False))

            Return list

        End Function

    End Class

End Namespace
