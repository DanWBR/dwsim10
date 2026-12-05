Imports System.Globalization
Imports System.Reflection
Imports DWSIM.Interfaces
Imports DWSIM.Drawing.SkiaSharp
Imports DWSIM.SharedClasses
Imports DWSIM.Thermodynamics.BaseClasses
Imports DWSIM.FlowsheetSolver
Imports DWSIM.Interfaces.Enums.GraphicObjects
Imports DWSIM.Drawing.SkiaSharp.GraphicObjects.Shapes
Imports DWSIM.UnitOperations.SpecialOps
Imports DWSIM.UnitOperations.UnitOperations
Imports DWSIM.UnitOperations.Reactors
Imports DWSIM.Thermodynamics.PropertyPackages
Imports DWSIM.Drawing.SkiaSharp.GraphicObjects
Imports DWSIM.Thermodynamics
Imports DWSIM.UnitOperations.Streams
Imports DWSIM.Thermodynamics.Streams
Imports ICSharpCode.SharpZipLib.Zip
Imports System.Diagnostics
Imports System.IO
Imports DWSIM.Drawing.SkiaSharp.GraphicObjects.Tables
Imports Python.Runtime
Imports Microsoft.Scripting.Hosting
Imports System.Text
Imports DWSIM.SharedClasses.Flowsheet
Imports System.Dynamic
Imports DWSIM.Interfaces.Enums
Imports DWSIM.GlobalSettings
Imports DWSIM.Thermodynamics.AdvancedEOS
Imports SkiaSharp
Imports System.Text.RegularExpressions
Imports System.Xml
Imports DWSIM.ExtensionMethods
Imports DWSIM.Localization

''' <summary>
''' Abstract base class for all DWSIM flowsheet implementations.
''' Provides core flowsheet functionality including simulation object management,
''' property package handling, calculation orchestration, undo/redo, scripting,
''' and XML serialization support.
''' </summary>
<System.Runtime.InteropServices.ComVisible(True)> Partial Public MustInherit Class FlowsheetBase

    Implements IFlowsheet, IFlowsheetCalculationQueue

    Private Shared ObjectList As New Dictionary(Of String, Interfaces.ISimulationObject)

    ''' <summary>
    ''' UI-supplied launcher for the data regression utility. Wired once at
    ''' app startup by each UI host (WinForms FormFlowsheet / Eto application
    ''' entry); FlowsheetBase.CallDataRegressionUtility delegates here so the
    ''' base class doesn't take a UI dependency. Returns Nothing if no host
    ''' has registered a launcher (e.g. headless contexts).
    ''' </summary>
    Public Shared Property DataRegressionLauncher As Func(Of String, String, String, IInteractionParameter)

    Public Function CallDataRegressionUtility(comp1 As String, comp2 As String, model As String) _
        As IInteractionParameter Implements IFlowsheet.CallDataRegressionUtility
        Dim launcher = DataRegressionLauncher
        If launcher Is Nothing Then Return Nothing
        Return launcher(comp1, comp2, model)
    End Function

    ''' <summary>Gets or sets a value indicating whether data loading is suppressed during deserialization.</summary>
    Public Property SupressDataLoading As Boolean = False

    ''' <summary>Gets or sets the weather data provider used for ambient condition lookups.</summary>
    Public Property WeatherProvider As IWeatherProvider = New SharedClasses.WeatherProvider() Implements IFlowsheet.WeatherProvider

    ''' <summary>Gets or sets a value indicating whether the flowsheet is operating in dynamic simulation mode.</summary>
    Public Property DynamicMode As Boolean = False Implements IFlowsheet.DynamicMode

    ''' <summary>Gets or sets the dynamics manager responsible for dynamic simulation scheduling and event handling.</summary>
    Public Property DynamicsManager As IDynamicsManager = New DynamicsManager.Manager Implements IFlowsheet.DynamicsManager

    ''' <summary>Gets or sets a dynamic property bag for attaching arbitrary extra data to the flowsheet at runtime.</summary>
    Public Property ExtraProperties As New ExpandoObject Implements IFlowsheet.ExtraProperties

    ''' <summary>Flowsheet configuration variables including units of measure, selected compounds, property packages, and solver settings.</summary>
    Public WithEvents Options As New SharedClasses.DWSIM.Flowsheet.FlowsheetVariables

    ''' <summary>Stack of serialized snapshots used to support undo operations.</summary>
    Public UndoStack As New Stack(Of Tuple(Of Enums.SnapshotType, XDocument))
    ''' <summary>Stack of serialized snapshots used to support redo operations.</summary>
    Public RedoStack As New Stack(Of Tuple(Of Enums.SnapshotType, XDocument))

    ''' <summary>Gets or sets the list of informational and diagnostic messages generated during simulation.</summary>
    Public Property MessagesLog As New List(Of String) Implements IFlowsheet.MessagesLog

    ''' <summary>Gets or sets the list of exceptions raised during the last calculation pass.</summary>
    Public Property ErrorMessages As List(Of Exception) Implements IFlowsheet.ErrorMessages

    ' the surface reads Lock Layout from the options even when no view has set its Flowsheet
    Private FlowsheetSurface As New GraphicsSurface With {.OptionsProvider = Function() FlowsheetOptions}

    ''' <summary>Collection of sensitivity analysis cases defined for this flowsheet.</summary>
    Public SensAnalysisCollection As New List(Of Optimization.SensitivityAnalysisCase)

    ''' <summary>Collection of optimization cases defined for this flowsheet.</summary>
    Public OptimizationCollection As New List(Of Optimization.OptimizationCase)

    Private Shared AvailablePropPacks As New Dictionary(Of String, IPropertyPackage)

    Public Shared Property AvailableUnitOperationExtensions As New Dictionary(Of String, IUnitOperationExtension)

    ''' <summary>Raised just before the flowsheet state is serialized to XML.</summary>
    Public Event FlowsheetSavingToXML(sender As Object, e As EventArgs)

    ''' <summary>Raised after the flowsheet state has been successfully serialized to XML.</summary>
    Public Event FlowsheetSavedToXML(sender As Object, e As EventArgs)

    ''' <summary>Raised just before the flowsheet state is deserialized from XML.</summary>
    Public Event FlowsheetLoadingFromXML(sender As Object, e As EventArgs)

    ''' <summary>Raised after the flowsheet state has been successfully deserialized from XML.</summary>
    Public Event FlowsheetLoadedFromXML(sender As Object, e As EventArgs)

    ''' <summary>Shared list of extender collections that add custom menu items or initialization scripts to flowsheet windows.</summary>
    Public Shared Extenders As New List(Of IExtenderCollection)

    ''' <summary>Gets or sets the dictionary of property packages available for selection in this flowsheet instance.</summary>
    Public Property AvailablePropertyPackages As Dictionary(Of String, IPropertyPackage) Implements IFlowsheet.AvailablePropertyPackages
        Get
            Return AvailablePropPacks
        End Get
        Set(value As Dictionary(Of String, IPropertyPackage))
            AvailablePropPacks = value
        End Set
    End Property

    ''' <summary>Gets or sets the list of unit-of-measure systems available for this flowsheet.</summary>
    Public Property AvailableSystemsOfUnits As New List(Of IUnitsOfMeasure) Implements IFlowsheet.AvailableSystemsOfUnits

    ''' <summary>Gets or sets the dictionary of external (plugin-defined) unit operations registered with this flowsheet.</summary>
    Public Property ExternalUnitOperations As New Dictionary(Of String, IExternalUnitOperation)

    ''' <summary>Gets or sets the dictionary of internal unit operations registered with this flowsheet.</summary>
    Public Property InternalUnitOperations As New Dictionary(Of String, IUnitOperation)

    ''' <summary>Gets or sets the dictionary of GHG emission compositions associated with streams in this flowsheet.</summary>
    Public Property GHGEmissionCompositions As Dictionary(Of String, IGHGComposition) = New Dictionary(Of String, IGHGComposition) Implements IFlowsheet.GHGEmissionCompositions

    Private loaded As Boolean = False

    Private rm, prm As Resources.ResourceManager

    ''' <summary>Delegate invoked to load spreadsheet data from the simulation XML document.</summary>
    Public LoadSpreadsheetData, SaveSpreadsheetData As Action(Of XDocument)

    ''' <summary>
    ''' Called while reading and writing the simulation file so a host can keep its own
    ''' section in it, the way the WinForms UI stores its panel layout. Each host is
    ''' responsible for a distinctly named element, since layouts are not interchangeable.
    ''' </summary>
    Public LoadLayoutData, SaveLayoutData As Action(Of XDocument)

    ''' <summary>Function that returns the active spreadsheet object for scripting access.</summary>
    Public GetSpreadsheetObjectFunc As Func(Of Object)

    ''' <summary>Function that retrieves cell values from the spreadsheet by range address.</summary>
    Public RetrieveSpreadsheetData As Func(Of String, List(Of String()))

    ''' <summary>Function that retrieves cell formatting information from the spreadsheet by range address.</summary>
    Public RetrieveSpreadsheetFormat As Func(Of String, List(Of String()))

    ''' <summary>Gets or sets custom script keyword definitions for flowsheet-level scripts.</summary>
    Public Property ScriptKeywordsF As String = ""

    ''' <summary>Gets or sets custom script keyword definitions for user-defined unit operation scripts.</summary>
    Public Property ScriptKeywordsU As String = ""

    ''' <summary>Optional translation function used to localize strings returned by <see cref="GetTranslatedString"/>.</summary>
    Protected _translatefunction As Func(Of String, String)

    ''' <summary>
    ''' Raises the new-data-loaded event. Override in derived classes to update the UI after data changes.
    ''' </summary>
    ''' <param name="sender">The object that triggered the data change.</param>
    ''' <param name="e">Event arguments carrying details about the newly loaded data.</param>
    Public Sub TriggerNewDataLoadedEvent(sender As Object, e As INewDataLoadedEventArgs) Implements IFlowsheet.TriggerNewDataLoadedEvent



    End Sub


    ''' <summary>Sets the resource manager used for resolving localised strings in this flowsheet.</summary>
    ''' <param name="_rm">A <see cref="Resources.ResourceManager"/> targeting the flowsheet string resources.</param>
    Public Sub SetResourcesManager(_rm As Resources.ResourceManager)
        rm = _rm
    End Sub

    ''' <summary>Sets the resource manager used for resolving localised property names in this flowsheet.</summary>
    ''' <param name="_prm">A <see cref="Resources.ResourceManager"/> targeting the property name resources.</param>
    Public Sub SetPropertyResourcesManager(_prm As Resources.ResourceManager)
        prm = _prm
    End Sub

    ''' <summary>Returns the resource manager used for resolving localised strings, or Nothing when none was set.</summary>
    ''' <remarks>Cloning a flowsheet has to carry these over, or the copy cannot resolve any string.</remarks>
    Public Function GetResourcesManager() As Resources.ResourceManager
        Return rm
    End Function

    ''' <summary>Returns the resource manager used for resolving localised property names, or Nothing when none was set.</summary>
    Public Function GetPropertyResourcesManager() As Resources.ResourceManager
        Return prm
    End Function

    ''' <summary>
    ''' Adds all compounds currently selected in the flowsheet to all phases of the given material stream,
    ''' then equalises the overall composition and recalculates mass fractions.
    ''' </summary>
    ''' <param name="ms">The material stream to populate with the selected compounds.</param>
    Public Sub AddCompoundsToMaterialStream(ms As IMaterialStream) Implements IFlowsheet.AddCompoundsToMaterialStream
        For Each phase As IPhase In ms.Phases.Values
            For Each comp In Me.Options.SelectedComponents.Values
                With phase
                    .Compounds.Add(comp.Name, New Compound(comp.Name, ""))
                    .Compounds(comp.Name).ConstantProperties = comp
                End With
            Next
        Next
        DirectCast(ms, MaterialStream).EqualizeOverallComposition()
        DirectCast(ms, MaterialStream).CalcOverallCompMassFractions()
    End Sub

    ''' <summary>Adds a graphic object to both the drawing surface and the <see cref="GraphicObjects"/> dictionary.</summary>
    ''' <param name="obj">The graphic object to add.</param>
    Public Sub AddGraphicObject(obj As IGraphicObject) Implements IFlowsheet.AddGraphicObject
        FlowsheetSurface.DrawingObjects.Add(obj)
        GraphicObjects.Add(obj.Name, obj)
    End Sub

    ''' <summary>Creates a simulation object of the specified type, places its graphic on the surface, and returns the new object.</summary>
    ''' <param name="t">The type of object to create.</param>
    ''' <param name="xcoord">The X coordinate on the drawing surface.</param>
    ''' <param name="ycoord">The Y coordinate on the drawing surface.</param>
    ''' <param name="tag">A user-visible label for the new object.</param>
    ''' <returns>The newly created <see cref="ISimulationObject"/>.</returns>
    Public Function AddObject(t As Enums.GraphicObjects.ObjectType, xcoord As Integer, ycoord As Integer, tag As String) As ISimulationObject Implements IFlowsheet.AddObject
        Dim id = Me.AddObjectToSurface(t, xcoord, ycoord, tag)
        Return Me.SimulationObjects(id)
    End Function

    ''' <summary>
    ''' Creates an annotation object and places it on the drawing surface.
    ''' </summary>
    ''' <remarks>
    ''' Annotations are graphics with no simulation object behind them: tables, charts, text,
    ''' pictures, rectangles and buttons. <see cref="AddObjectToSurface"/> only builds simulation
    ''' objects and has no case for any of them, so asking it for one used to come back as a null
    ''' reference. Each host used to construct these by hand instead; this is the shared way in.
    ''' </remarks>
    ''' <param name="t">The annotation type to create.</param>
    ''' <param name="xcoord">The X coordinate on the drawing surface.</param>
    ''' <param name="ycoord">The Y coordinate on the drawing surface.</param>
    ''' <param name="tag">A user-visible label; a numbered one is generated when left empty.</param>
    ''' <returns>The new graphic object, or Nothing if the type is not an annotation.</returns>
    Public Function AddGraphicObject(t As ObjectType, xcoord As Integer, ycoord As Integer,
                                     Optional tag As String = "",
                                     Optional image As SKImage = Nothing) As IGraphicObject

        Dim gObj As GraphicObject = Nothing
        Dim prefix As String = ""

        Select Case t

            Case ObjectType.GO_Text
                gObj = New TextGraphic(xcoord, ycoord, "TEXT")
                prefix = "TEXT"

            Case ObjectType.GO_HTMLText
                gObj = New HTMLTextGraphic(xcoord, ycoord)
                prefix = "HTMLTEXT"

            Case ObjectType.GO_MarkdownText
                gObj = New MarkdownTextGraphic(xcoord, ycoord)
                prefix = "MDTEXT"

            Case ObjectType.GO_Rectangle
                gObj = New RectangleGraphic(New SKPoint(xcoord, ycoord), "")
                prefix = "RECT"

            Case ObjectType.GO_Button
                gObj = New ButtonGraphic(New SKPoint(xcoord, ycoord), "CLICK ME")
                prefix = "BTN"

            Case ObjectType.GO_Image
                gObj = New EmbeddedImageGraphic(xcoord, ycoord, image)
                gObj.Width = If(image Is Nothing, 100, image.Width)
                gObj.Height = If(image Is Nothing, 100, image.Height)
                prefix = "IMAGE"

            Case ObjectType.GO_Table
                gObj = New TableGraphic(xcoord, ycoord)
                prefix = "PROPERTYTABLE"

            Case ObjectType.GO_MasterTable
                gObj = New MasterTableGraphic(xcoord, ycoord)
                prefix = "MASTERTABLE"

            Case ObjectType.GO_SpreadsheetTable
                gObj = New SpreadsheetTableGraphic(xcoord, ycoord)
                prefix = "STABLE"

            Case ObjectType.GO_Chart
                gObj = New Charts.OxyPlotGraphic(xcoord, ycoord)
                gObj.Width = 500
                gObj.Height = 400
                prefix = "CHART"

            Case Else
                Return Nothing

        End Select

        RegisterSnapshot(SnapshotType.ObjectAddedOrRemoved)

        gObj.ObjectType = t
        gObj.Name = prefix & "-" & Guid.NewGuid().ToString()
        gObj.Flowsheet = Me

        ' The table and chart graphics declare their own Flowsheet property, which shadows the one on
        ' GraphicObject: the assignment above reaches the base property only, leaving theirs Nothing, and
        ' their Draw dereferences it. Assign through the concrete type as well, the way LoadProcessData
        ' already does for the objects it restores from a file.
        If TypeOf gObj Is TableGraphic Then
            DirectCast(gObj, TableGraphic).Flowsheet = Me
        ElseIf TypeOf gObj Is MasterTableGraphic Then
            DirectCast(gObj, MasterTableGraphic).Flowsheet = Me
        ElseIf TypeOf gObj Is SpreadsheetTableGraphic Then
            DirectCast(gObj, SpreadsheetTableGraphic).Flowsheet = Me
        ElseIf TypeOf gObj Is Charts.OxyPlotGraphic Then
            DirectCast(gObj, Charts.OxyPlotGraphic).Flowsheet = Me
        End If

        If tag <> "" Then
            gObj.Tag = tag
        Else
            gObj.Tag = prefix & (FlowsheetSurface.DrawingObjects.Where(Function(o) o.ObjectType = t).Count + 1).ToString()
        End If

        ' the chart and the picture carry their own size; everything else grows to fit its content
        If t <> ObjectType.GO_Chart And t <> ObjectType.GO_Image Then gObj.AutoSize = True

        FlowsheetSurface.DrawingObjects.Add(gObj)

        Return gObj

    End Function

    ''' <summary>Creates a simulation object with an explicit ID, places its graphic on the surface, and returns the new object.</summary>
    ''' <param name="t">The type of object to create.</param>
    ''' <param name="xcoord">The X coordinate on the drawing surface.</param>
    ''' <param name="ycoord">The Y coordinate on the drawing surface.</param>
    ''' <param name="id">The unique identifier to assign to the new object.</param>
    ''' <param name="tag">A user-visible label for the new object.</param>
    ''' <returns>The newly created <see cref="ISimulationObject"/>.</returns>
    Public Function AddObject(t As Enums.GraphicObjects.ObjectType, xcoord As Integer, ycoord As Integer, id As String, tag As String) As ISimulationObject Implements IFlowsheet.AddObject
        Me.AddObjectToSurface(t, xcoord, ycoord, tag, id)
        Return Me.SimulationObjects(id)
    End Function

    ''' <summary>Registers a property package with the flowsheet, assigning a unique ID and tag if not already set.</summary>
    ''' <param name="obj">The property package to add.</param>
    Public Sub AddPropertyPackage(obj As IPropertyPackage) Implements IFlowsheet.AddPropertyPackage
        If obj.UniqueID = "" Then obj.UniqueID = Guid.NewGuid().ToString()
        If obj.Tag = "" Then obj.Tag = obj.GetType().Name
        obj.Flowsheet = Me
        Me.Options.PropertyPackages.Add(obj.UniqueID, obj)
    End Sub

    ''' <summary>Adds a simulation object directly to the <see cref="SimulationObjects"/> dictionary without creating a graphic counterpart.</summary>
    ''' <param name="obj">The simulation object to add.</param>
    Public Sub AddSimulationObject(obj As ISimulationObject) Implements IFlowsheet.AddSimulationObject
        SimulationObjects.Add(obj.Name, obj)
    End Sub

    ''' <summary>Checks whether the flowsheet solver should pause or abort the current calculation, e.g. on user request.</summary>
    Public Sub CheckStatus() Implements IFlowsheet.CheckStatus
        FlowsheetSolver.FlowsheetSolver.CheckCalculatorStatus()
    End Sub

    ''' <summary>Connects two graphic objects via their connector ports and registers an undo snapshot.</summary>
    ''' <param name="gobjfrom">The source graphic object.</param>
    ''' <param name="gobjto">The target graphic object.</param>
    ''' <param name="fromidx">The output connector index on the source object.</param>
    ''' <param name="toidx">The input connector index on the target object.</param>
    Public Sub ConnectObjects(gobjfrom As IGraphicObject, gobjto As IGraphicObject, fromidx As Integer, toidx As Integer) Implements IFlowsheet.ConnectObjects
        RegisterSnapshot(SnapshotType.ObjectAddedOrRemoved)
        FlowsheetSurface.ConnectObject(CType(gobjfrom, GraphicObject), CType(gobjto, GraphicObject), fromidx, toidx)
    End Sub

    ''' <summary>Disconnects two previously connected graphic objects and registers an undo snapshot.</summary>
    ''' <param name="gobjfrom">The source graphic object to disconnect from.</param>
    ''' <param name="gobjto">The target graphic object to disconnect.</param>
    Public Sub DisconnectObjects(gobjfrom As IGraphicObject, gobjto As IGraphicObject) Implements IFlowsheet.DisconnectObjects
        RegisterSnapshot(SnapshotType.ObjectAddedOrRemoved)
        FlowsheetSurface.DisconnectObject(CType(gobjfrom, GraphicObject), CType(gobjto, GraphicObject), False)
    End Sub

    ''' <summary>
    ''' Connects two simulation objects. If both are unit operations, an intermediate material stream is
    ''' created automatically and positioned between them.
    ''' </summary>
    ''' <param name="objFrom">The upstream simulation object.</param>
    ''' <param name="objTo">The downstream simulation object.</param>
    ''' <param name="fromidx">The output connector index on the upstream object.</param>
    ''' <param name="toidx">The input connector index on the downstream object.</param>
    Public Sub Connect(objFrom As ISimulationObject, objTo As ISimulationObject, fromidx As Integer, toidx As Integer) Implements IFlowsheet.Connect
        If (TypeOf objFrom Is IUnitOperation Or TypeOf objFrom Is IRecycle) And (TypeOf objTo Is IUnitOperation Or TypeOf objTo Is IRecycle) Then
            Dim x = (objTo.GraphicObject.X + objFrom.GraphicObject.X + objFrom.GraphicObject.Width) / 2
            Dim y = (objTo.GraphicObject.Y + objFrom.GraphicObject.Y) / 2
            Dim stream = AddObject(ObjectType.MaterialStream, CInt(x), CInt(y), "")
            If objTo.GraphicObject.X < objFrom.GraphicObject.X Then stream.GraphicObject.FlippedH = True
            ConnectObjects(objFrom.GraphicObject, stream.GraphicObject, fromidx, 0)
            ConnectObjects(stream.GraphicObject, objTo.GraphicObject, 0, toidx)
        Else
            ConnectObjects(objFrom.GraphicObject, objTo.GraphicObject, fromidx, toidx)
        End If
    End Sub

    ''' <summary>Disconnects two previously connected simulation objects via their graphic representations.</summary>
    ''' <param name="objFrom">The upstream simulation object.</param>
    ''' <param name="objTo">The downstream simulation object.</param>
    Public Sub Disconnect(objFrom As ISimulationObject, objTo As ISimulationObject) Implements IFlowsheet.Disconnect
        DisconnectObjects(objFrom.GraphicObject, objTo.GraphicObject)
    End Sub

    ''' <summary>
    ''' Removes a graphic object and its associated simulation object from the flowsheet,
    ''' automatically disconnecting all attached connectors and cleaning up spec/adjust references.
    ''' </summary>
    ''' <param name="sender">The event sender (can be <c>Nothing</c>).</param>
    ''' <param name="e">Event arguments (can be <see cref="EventArgs.Empty"/>).</param>
    ''' <param name="gobj">The graphic object to delete.</param>
    ''' <param name="confirmation">When <c>True</c>, the implementation may prompt the user for confirmation.</param>
    ''' <param name="triggercalc">When <c>True</c>, triggers a recalculation after deletion.</param>
    Public Sub DeleteSelectedObject(ByVal sender As System.Object, ByVal e As System.EventArgs, gobj As IGraphicObject, Optional ByVal confirmation As Boolean = True, Optional ByVal triggercalc As Boolean = False) Implements IFlowsheet.DeleteSelectedObject

        RegisterSnapshot(SnapshotType.ObjectAddedOrRemoved)

        'one deletion is one undo step: the disconnections below would each register a snapshot of their own, and a
        'single Undo would then restore the flowsheet halfway through the deletion
        _snapshotSuspendCount += 1

        Try

        If Not gobj Is Nothing Then

            Dim namesel As String = gobj.Name
            If Not gobj.IsConnector Then

                If gobj.IsEnergyStream Then

                    Dim InCon, OutCon As IConnectionPoint
                    For Each InCon In gobj.InputConnectors
                        If InCon.IsAttached = True Then DisconnectObjects(InCon.AttachedConnector.AttachedFrom, gobj)
                    Next
                    For Each OutCon In gobj.OutputConnectors
                        If OutCon.IsAttached = True Then DisconnectObjects(gobj, OutCon.AttachedConnector.AttachedTo)
                    Next

                    'DWSIM

                    Me.SimulationObjects.Remove(namesel)
                    Me.GraphicObjects.Remove(namesel)
                    Me.FlowsheetSurface.DeleteSelectedObject(gobj)

                Else

                    If gobj.ObjectType = ObjectType.GO_Table Or
                        gobj.ObjectType = ObjectType.GO_FloatingTable Or
                        gobj.ObjectType = ObjectType.GO_MasterTable Or
                        gobj.ObjectType = ObjectType.GO_SpreadsheetTable Or
                        gobj.ObjectType = ObjectType.GO_Text Or
                        gobj.ObjectType = ObjectType.GO_HTMLText Or
                        gobj.ObjectType = ObjectType.GO_MarkdownText Or
                        gobj.ObjectType = ObjectType.GO_Button Or
                        gobj.ObjectType = ObjectType.GO_Chart Then

                        Me.FlowsheetSurface.DeleteSelectedObject(gobj)

                    Else

                        Dim obj As ISimulationObject = Me.SimulationObjects(gobj.Name)

                        If gobj.EnergyConnector.IsAttached = True Then DisconnectObjects(gobj, gobj.EnergyConnector.AttachedConnector.AttachedTo)

                        Dim InCon, OutCon As IConnectionPoint
                        For Each InCon In gobj.InputConnectors
                            Try
                                If InCon.IsAttached = True Then DisconnectObjects(InCon.AttachedConnector.AttachedFrom, gobj)
                            Catch ex As Exception

                            End Try
                        Next

                        For Each OutCon In gobj.OutputConnectors
                            Try
                                If OutCon.IsAttached = True Then DisconnectObjects(gobj, OutCon.AttachedConnector.AttachedTo)
                            Catch ex As Exception

                            End Try
                        Next

                        If gobj.ObjectType = ObjectType.OT_Spec Then
                            Dim specobj As Spec = CType(SimulationObjects(namesel), Spec)
                            If Me.SimulationObjects.ContainsKey(specobj.TargetObjectData.ID) Then
                                Me.SimulationObjects(specobj.TargetObjectData.ID).IsSpecAttached = False
                                Me.SimulationObjects(specobj.TargetObjectData.ID).AttachedSpecId = ""
                            End If
                            If Me.SimulationObjects.ContainsKey(specobj.SourceObjectData.ID) Then
                                Me.SimulationObjects(specobj.SourceObjectData.ID).IsSpecAttached = False
                                Me.SimulationObjects(specobj.SourceObjectData.ID).AttachedSpecId = ""
                            End If
                        ElseIf gobj.ObjectType = ObjectType.OT_Adjust Then
                            Dim adjobj As Adjust = CType(SimulationObjects(namesel), Adjust)
                            If Me.SimulationObjects.ContainsKey(adjobj.ManipulatedObjectData.ID) Then
                                Me.SimulationObjects(adjobj.ManipulatedObjectData.ID).IsAdjustAttached = False
                                Me.SimulationObjects(adjobj.ManipulatedObjectData.ID).AttachedAdjustId = ""
                            End If
                            If Me.SimulationObjects.ContainsKey(adjobj.ControlledObjectData.ID) Then
                                Me.SimulationObjects(adjobj.ControlledObjectData.ID).IsAdjustAttached = False
                                Me.SimulationObjects(adjobj.ControlledObjectData.ID).AttachedAdjustId = ""
                            End If
                            If Me.SimulationObjects.ContainsKey(adjobj.ReferencedObjectData.ID) Then
                                Me.SimulationObjects(adjobj.ReferencedObjectData.ID).IsAdjustAttached = False
                                Me.SimulationObjects(adjobj.ReferencedObjectData.ID).AttachedAdjustId = ""
                            End If
                        ElseIf gobj.ObjectType = ObjectType.Controller_PID Then
                            Dim adjobj As PIDController = CType(SimulationObjects(namesel), PIDController)
                            If Me.SimulationObjects.ContainsKey(adjobj.ManipulatedObjectData.ID) Then
                                Me.SimulationObjects(adjobj.ManipulatedObjectData.ID).IsAdjustAttached = False
                                Me.SimulationObjects(adjobj.ManipulatedObjectData.ID).AttachedAdjustId = ""
                            End If
                            If Me.SimulationObjects.ContainsKey(adjobj.ControlledObjectData.ID) Then
                                Me.SimulationObjects(adjobj.ControlledObjectData.ID).IsAdjustAttached = False
                                Me.SimulationObjects(adjobj.ControlledObjectData.ID).AttachedAdjustId = ""
                            End If
                            If Me.SimulationObjects.ContainsKey(adjobj.ReferencedObjectData.ID) Then
                                Me.SimulationObjects(adjobj.ReferencedObjectData.ID).IsAdjustAttached = False
                                Me.SimulationObjects(adjobj.ReferencedObjectData.ID).AttachedAdjustId = ""
                            End If
                        End If

                        Me.SimulationObjects.Remove(namesel)
                        Me.GraphicObjects.Remove(namesel)

                        Me.FlowsheetSurface.DeleteSelectedObject(gobj)

                    End If


                End If

            End If

        End If

        Finally
            _snapshotSuspendCount -= 1
        End Try

    End Sub

    ''' <summary>Displays a form or panel within the flowsheet's docking area. Must be implemented by the concrete UI host.</summary>
    ''' <param name="form">The form or dockable panel to display.</param>
    Public MustOverride Sub DisplayForm(form As Object) Implements IFlowsheet.DisplayForm

    ''' <summary>Gets or sets the full file path of the simulation file on disk.</summary>
    Public Property FilePath As String Implements IFlowsheet.FilePath

    ''' <summary>Gets the flowsheet configuration options (units, compounds, property packages, solver settings).</summary>
    Public ReadOnly Property FlowsheetOptions As IFlowsheetOptions Implements IFlowsheet.FlowsheetOptions
        Get
            Return Options
        End Get
    End Property

    ''' <summary>Returns the graphic object whose user-visible tag matches the specified value.</summary>
    ''' <param name="tag">The tag string to search for.</param>
    ''' <returns>The matching <see cref="IGraphicObject"/>, or <c>Nothing</c> if not found.</returns>
    Public Function GetFlowsheetGraphicObject(tag As String) As IGraphicObject

        Return SimulationObjects.Values.Where(Function(x) x.GraphicObject.Tag = tag).FirstOrDefault?.GraphicObject

    End Function

    ''' <summary>Returns the simulation object whose user-visible tag matches the specified value.</summary>
    ''' <param name="tag">The tag string to search for.</param>
    ''' <returns>The matching <see cref="ISimulationObject"/>, or <c>Nothing</c> if not found.</returns>
    Public Function GetFlowsheetSimulationObject(tag As String) As ISimulationObject Implements IFlowsheet.GetFlowsheetSimulationObject

        Return SimulationObjects.Values.Where(Function(x) x.GraphicObject.Tag = tag).FirstOrDefault

    End Function

    ''' <summary>Creates and returns a new empty flowsheet instance of the same concrete type.</summary>
    ''' <returns>A new <see cref="IFlowsheet"/> instance.</returns>
    Public MustOverride Function GetNewInstance() As IFlowsheet Implements IFlowsheet.GetNewInstance

    ''' <summary>
    ''' Returns the currently selected simulation object, or searches by tag if one is provided.
    ''' </summary>
    ''' <param name="tag">An optional tag to search by. Pass <c>Nothing</c> or an empty string to return the currently selected object.</param>
    ''' <returns>The matching <see cref="ISimulationObject"/>, or <c>Nothing</c> if none is selected or found.</returns>
    Public Function GetSelectedFlowsheetSimulationObject(tag As String) As ISimulationObject Implements IFlowsheet.GetSelectedFlowsheetSimulationObject
        If tag Is Nothing OrElse tag = "" Then
            If FlowsheetSurface.SelectedObject IsNot Nothing Then
                If SimulationObjects.ContainsKey(FlowsheetSurface.SelectedObject.Name) Then Return SimulationObjects(FlowsheetSurface.SelectedObject.Name) Else Return Nothing
            Else
                Return Nothing
            End If
        Else
            Return SimulationObjects.Values.Where(Function(x) x.GraphicObject.Tag = tag).FirstOrDefault
        End If
    End Function

    ''' <summary>Returns the underlying <see cref="GraphicsSurface"/> used for drawing and hit-testing flowsheet objects.</summary>
    ''' <returns>The drawing surface object.</returns>
    Public Function GetSurface() As Object Implements IFlowsheet.GetSurface
        Return FlowsheetSurface
    End Function

    ''' <summary>Returns the UI control that hosts the drawing surface, or <c>Nothing</c> in non-UI contexts.</summary>
    ''' <returns>The surface host control, or <c>Nothing</c>.</returns>
    Public Function GetSurfaceControl() As Object Implements IFlowsheet.GetSurfaceControl
        Return Nothing
    End Function

    ''' <summary>
    ''' Looks up a localised string by key, searching flowsheet string resources first, then property name resources.
    ''' Falls back to the original key if no translation is found. The text comes in the language of
    ''' the interface when the catalogs (locales/*.po) carry it, and in English otherwise.
    ''' </summary>
    ''' <param name="text">The resource key or property path to translate.</param>
    ''' <returns>The localised string, or <paramref name="text"/> if no translation exists.</returns>
    Public Function GetTranslatedString(text As String) As String Implements IFlowsheet.GetTranslatedString

        If _translatefunction IsNot Nothing Then
            Return _translatefunction.Invoke(text)
        End If

        Return GetTranslatedString(text, Global.DWSIM.Localization.L10n.Current)

    End Function

    ''' <summary>
    ''' Looks up a string by key in the English resources and translates it with the translator of
    ''' a language: "Strings/&lt;key&gt;" for the flowsheet strings, "Properties/&lt;key&gt;" for the
    ''' property names.
    ''' </summary>
    Private Function GetTranslatedString(text As String, translator As Global.DWSIM.Localization.Translator) As String

        If rm Is Nothing Then
            rm = New Resources.ResourceManager("DWSIM.FlowsheetBase.Strings", Assembly.GetExecutingAssembly())
        End If

        ' Resolve against the embedded neutral (invariant) resource explicitly. Without a CultureInfo,
        ' ResourceManager honors Thread.CurrentUICulture and tries to load the en-US satellite assembly,
        ' which throws a NullReferenceException (InternalGetSatelliteAssembly) in headless/automation runs.
        ' This path is only reached when no GUI translate function is injected (see _translatefunction above).
        Dim ttext As String = rm.GetString(text, Globalization.CultureInfo.InvariantCulture)

        If Not ttext Is Nothing AndAlso Not ttext.Equals(text) Then
            Return translator.Key("Strings/" + text, ttext)
        Else
            If prm Is Nothing Then
                prm = New Resources.ResourceManager("DWSIM.FlowsheetBase.Properties", Assembly.GetExecutingAssembly())
            End If
            Try
                If text.Split("/"c).Length = 2 Then
                    Dim prop As String = text.Split("/"c)(0)
                    Dim ttext2 As String = prm.GetString(prop, Globalization.CultureInfo.InvariantCulture)
                    If ttext2 Is Nothing Then Return text Else Return translator.Key("Properties/" + prop, ttext2) + " / " + text.Split("/"c)(1)
                Else
                    Dim ttext2 As String = prm.GetString(text, Globalization.CultureInfo.InvariantCulture)
                    If ttext2 Is Nothing Then Return text Else Return translator.Key("Properties/" + text, ttext2)
                End If
            Catch ex As Exception
                Return text
            End Try
        End If

    End Function

    ''' <summary>
    ''' Looks up a string by key and translates it into <paramref name="locale"/> ("en", "pt-BR"...),
    ''' whatever the language of the interface is. An empty locale means the language of the interface.
    ''' </summary>
    ''' <param name="text">The resource key or property path to translate.</param>
    ''' <param name="locale">The language of the text.</param>
    ''' <returns>The localised string.</returns>
    Public Function GetTranslatedString(text As String, locale As String) As String Implements IFlowsheet.GetTranslatedString
        If String.IsNullOrEmpty(locale) Then Return GetTranslatedString(text)
        Return GetTranslatedString(text, Global.DWSIM.Localization.L10n.For(locale))
    End Function

    ''' <summary>Gets or sets the dictionary of all graphic objects currently placed on the flowsheet surface, keyed by unique ID.</summary>
    Public Property GraphicObjects As New Dictionary(Of String, IGraphicObject) Implements IFlowsheet.GraphicObjects

    ''' <summary>Gets or sets the dictionary of property packages attached to this flowsheet, keyed by unique ID.</summary>
    Public Property PropertyPackages As Dictionary(Of String, IPropertyPackage) Implements IFlowsheet.PropertyPackages
        Get
            Return Options.PropertyPackages
        End Get
        Set(value As Dictionary(Of String, IPropertyPackage))
            Options.PropertyPackages = value
        End Set
    End Property

    ''' <summary>Gets or sets the dictionary of reactions defined for this flowsheet, keyed by unique ID.</summary>
    Public Property Reactions As Dictionary(Of String, IReaction) Implements IFlowsheet.Reactions
        Get
            Return Options.Reactions
        End Get
        Set(value As Dictionary(Of String, IReaction))
            Options.Reactions = value
        End Set
    End Property

    ''' <summary>Gets or sets the dictionary of reaction sets (groups of reactions) defined for this flowsheet, keyed by name.</summary>
    Public Property ReactionSets As Dictionary(Of String, IReactionSet) Implements IFlowsheet.ReactionSets
        Get
            Return Options.ReactionSets
        End Get
        Set(value As Dictionary(Of String, IReactionSet))
            Options.ReactionSets = value
        End Set
    End Property

    ''' <summary>Gets or sets a value indicating whether flowsheet messages should be redirected to an external listener instead of the UI log.</summary>
    Public Property RedirectMessages As Boolean Implements IFlowsheet.RedirectMessages

    ''' <summary>Requests a full flowsheet calculation using the configured solver mode.</summary>
    Public Sub Solve()

        RequestCalculation()

    End Sub

    ''' <summary>
    ''' Requests a flowsheet calculation, optionally scoped to a single changed object.
    ''' When <paramref name="sender"/> is provided the object is queued and the solver runs asynchronously.
    ''' </summary>
    ''' <param name="sender">The simulation object that triggered the recalculation, or <c>Nothing</c> for a full solve.</param>
    ''' <param name="ChangeCalculationOrder">When <c>True</c>, recalculates the optimal calculation order before solving.</param>
    Public Sub RequestCalculation(Optional sender As ISimulationObject = Nothing, Optional ChangeCalculationOrder As Boolean = False) Implements IFlowsheet.RequestCalculation

        If Not sender Is Nothing Then

            'Call function to calculate flowsheet
            Dim objargs As New CalculationArgs
            With objargs
                .Calculated = False
                .Tag = sender.GraphicObject.Tag
                .Name = sender.Name
                .ObjectType = sender.GraphicObject.ObjectType
                .Sender = "PropertyGrid"
            End With

            CalculationQueue.Enqueue(objargs)

            Task.Factory.StartNew(Sub()
                                      FlowsheetSolver.FlowsheetSolver.SolveFlowsheet(Me, GlobalSettings.Settings.SolverMode, , True)
                                  End Sub)

        Else

            FlowsheetSolver.FlowsheetSolver.SolveFlowsheet(Me, GlobalSettings.Settings.SolverMode, ChangeCalcOrder:=ChangeCalculationOrder)

        End If

    End Sub

    ''' <summary>Requests a full flowsheet calculation, optionally blocking the calling thread until it completes.</summary>
    ''' <param name="Wait">When <c>True</c>, the call blocks until the solver finishes; otherwise it runs on a background task.</param>
    Public Sub RequestCalculation2(Wait As Boolean) Implements IFlowsheet.RequestCalculation2

        If Not Wait Then
            Task.Factory.StartNew(Sub()
                                      FlowsheetSolver.FlowsheetSolver.SolveFlowsheet(Me, GlobalSettings.Settings.SolverMode)
                                  End Sub)
        Else
            FlowsheetSolver.FlowsheetSolver.SolveFlowsheet(Me, GlobalSettings.Settings.SolverMode)
        End If

    End Sub

    ''' <summary>Requests a calculation scoped to a single object, or a full solve when <paramref name="Obj"/> is <c>Nothing</c>.</summary>
    ''' <param name="Obj">The simulation object to recalculate, or <c>Nothing</c> for a full flowsheet solve.</param>
    ''' <param name="Wait">When <c>True</c>, blocks until the calculation completes.</param>
    Public Sub RequestCalculation3(Obj As ISimulationObject, Wait As Boolean) Implements IFlowsheet.RequestCalculation3

        If Obj Is Nothing Then
            RequestCalculation2(Wait)
        Else
            RequestCalculation(Obj)
        End If

    End Sub

    ''' <summary>Runs a full flowsheet calculation synchronously and returns any exceptions raised during the solve.</summary>
    ''' <returns>A list of exceptions from the calculation pass, or an empty list on success.</returns>
    Public Function RequestCalculationAndWait() As List(Of Exception) Implements IFlowsheet.RequestCalculationAndWait

        Return FlowsheetSolver.FlowsheetSolver.SolveFlowsheet(Me, GlobalSettings.Settings.SolverMode)

    End Function

    ''' <summary>Marks all simulation objects as dirty and uncalculated, forcing a full recalculation on the next solve request.</summary>
    Public Sub ResetCalculationStatus() Implements IFlowsheet.ResetCalculationStatus

        For Each obj In SimulationObjects.Values
            obj.SetDirtyStatus(True)
            obj.Calculated = False
            obj.GraphicObject.Calculated = False
        Next

    End Sub

    ''' <summary>Gets or sets the ordered dictionary of compounds currently selected for this flowsheet, sorted according to the configured ordering mode.</summary>
    Public Property SelectedCompounds As Dictionary(Of String, ICompoundConstantProperties) Implements IFlowsheet.SelectedCompounds
        Get
            If Options.CompoundOrderingMode = CompoundOrdering.AsAdded Then Return Options.SelectedComponents
            Return Options.SelectedComponents.InFlowsheetOrder(Function(c) c.Value, Options).ToDictionary(Function(k) k.Key, Function(k) k.Value)
        End Get
        Set(value As Dictionary(Of String, ICompoundConstantProperties))
            Options.SelectedComponents = value
        End Set
    End Property

    ''' <summary>Writes a debug message at the specified verbosity level to the diagnostic output. Must be implemented by the concrete host.</summary>
    ''' <param name="text">The message text.</param>
    ''' <param name="level">The verbosity level (higher values indicate more detail).</param>
    Public MustOverride Sub ShowDebugInfo(text As String, level As Integer) Implements IFlowsheet.ShowDebugInfo

    ''' <summary>Displays a message to the user via the log panel or equivalent output. Must be implemented by the concrete host.</summary>
    ''' <param name="text">The message text.</param>
    ''' <param name="mtype">The message severity/type.</param>
    ''' <param name="exceptionID">An optional identifier linking the message to a specific exception record.</param>
    Public MustOverride Sub ShowMessage(text As String, mtype As IFlowsheet.MessageType, Optional ByVal exceptionID As String = "") Implements IFlowsheet.ShowMessage

    ''' <summary>Writes an informational message to the log. Scripts and plugins call this on the
    ''' flowsheet object; it lives on the public base class so the scripting engine can resolve it
    ''' even when the concrete host type (e.g. the Avalonia flowsheet) is not public.</summary>
    ''' <param name="text">The message text.</param>
    Public Overridable Sub WriteMessage(text As String)
        ShowMessage(text, IFlowsheet.MessageType.Information)
    End Sub

    ''' <summary>
    ''' Update the AI status label. Default implementation is a no-op;
    ''' overridden in FormFlowsheet (WinForms) where AiLabel1 exists.
    ''' </summary>
    Public Overridable Sub UpdateAILabelStatus(text As String, isWorking As Boolean) Implements IFlowsheet.UpdateAILabelStatus
        ' no-op in headless / cross-platform flowsheets
    End Sub

    ''' <summary>Gets or sets the dictionary of all simulation objects in this flowsheet, keyed by unique ID.</summary>
    Public Property SimulationObjects As New Dictionary(Of String, ISimulationObject) Implements IFlowsheet.SimulationObjects

    ''' <summary>Refreshes all open property editors to reflect the current state of simulation objects. Must be implemented by the concrete host.</summary>
    Public MustOverride Sub UpdateOpenEditForms() Implements IFlowsheet.UpdateOpenEditForms

    ''' <summary>Closes all currently open property editors. Must be implemented by the concrete host.</summary>
    Public MustOverride Sub CloseOpenEditForms() Implements IFlowsheet.CloseOpenEditForms

    ''' <summary>Gets or sets the FIFO queue of pending calculation requests consumed by the flowsheet solver.</summary>
    Public Property CalculationQueue As New Queue(Of ICalculationArgs) Implements IFlowsheetCalculationQueue.CalculationQueue

    ''' <summary>
    ''' Creates a simulation object identified by its human-readable type name and places it on the flowsheet surface.
    ''' </summary>
    ''' <param name="typename">The display name of the object type (e.g. "Pump", "Distillation Column").</param>
    ''' <param name="x">The X coordinate on the drawing surface.</param>
    ''' <param name="y">The Y coordinate on the drawing surface.</param>
    ''' <param name="tag">An optional user-visible label. Auto-generated when empty.</param>
    ''' <param name="id">An optional unique ID. A new GUID-based ID is assigned when empty.</param>
    ''' <param name="CreateConnected">When <c>True</c>, automatically creates and connects surrounding stream objects.</param>
    ''' <returns>The newly created <see cref="ISimulationObject"/>, or <c>Nothing</c> if the type name is unrecognised.</returns>
    Public Function AddObject(ByVal typename As String, ByVal x As Integer, ByVal y As Integer, Optional ByVal tag As String = "",
                              Optional ByVal id As String = "", Optional CreateConnected As Boolean = False) As ISimulationObject

        Select Case typename

            Case "Controller Block"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.OT_Adjust, x, y, tag,,, CreateConnected))

            Case "Specification Block"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.OT_Spec, x, y, tag,,, CreateConnected))

            Case "Recycle Block"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.OT_Recycle, x, y, tag,,, CreateConnected))

            Case "Information Carrier"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.OT_InformationCarrier, x, y, tag,,, CreateConnected))

            Case "Energy Recycle Block"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.OT_EnergyRecycle, x, y, tag,,, CreateConnected))

            Case "Stream Mixer"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.NodeIn, x, y, tag,,, CreateConnected))

            Case "Stream Splitter"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.NodeOut, x, y, tag,,, CreateConnected))

            Case "Pump"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Pump, x, y, tag,,, CreateConnected))

            Case "Tank"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Tank, x, y, tag,,, CreateConnected))

            Case "Gas-Liquid Separator"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Vessel, x, y, tag,,, CreateConnected))

            Case "Material Stream"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.MaterialStream, x, y, tag,,, CreateConnected))

            Case "Energy Stream"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.EnergyStream, x, y, tag,,, CreateConnected))

            Case "Compressor"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Compressor, x, y, tag,,, CreateConnected))

            Case "Expander (Turbine)"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Expander, x, y, tag,,, CreateConnected))

            Case "Heater"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Heater, x, y, tag,,, CreateConnected))

            Case "Cooler"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Cooler, x, y, tag,,, CreateConnected))

            Case "Pipe Segment"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Pipe, x, y, tag,,, CreateConnected))

            Case "Valve"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Valve, x, y, tag,,, CreateConnected))

            Case "Conversion Reactor"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.RCT_Conversion, x, y, tag,,, CreateConnected))

            Case "Equilibrium Reactor"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.RCT_Equilibrium, x, y, tag,,, CreateConnected))

            Case "Gibbs Reactor"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.RCT_Gibbs, x, y, tag,,, CreateConnected))

            Case "Plug-Flow Reactor (PFR)"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.RCT_PFR, x, y, tag,,, CreateConnected))

            Case "Continuous Stirred Tank Reactor (CSTR)"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.RCT_CSTR, x, y, tag,,, CreateConnected))

            Case "Polymerization Reactor", "Free-Radical Polymerization Reactor"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.RCT_Polymerization, x, y, tag,,, CreateConnected))

            Case "Heat Exchanger"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.HeatExchanger, x, y, tag,,, CreateConnected))

            Case "Shortcut Column"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.ShortcutColumn, x, y, tag,,, CreateConnected))

            Case "Distillation Column"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.DistillationColumn, x, y, tag,,, CreateConnected))

            Case "Absorption Column", "Absorption/Extraction Column"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.AbsorptionColumn, x, y, tag,,, CreateConnected))

            Case "Compound Separator"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.ComponentSeparator, x, y, tag,,, CreateConnected))

            Case "Solids Separator"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.SolidSeparator, x, y, tag,,, CreateConnected))

            Case "Filter"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Filter, x, y, tag,,, CreateConnected))

            Case "Orifice Plate"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.OrificePlate, x, y, tag,,, CreateConnected))

            Case "Python Script"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.CustomUO, x, y, tag,,, CreateConnected))

            Case "Spreadsheet"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.ExcelUO, x, y, tag,,, CreateConnected))

            Case "Flowsheet"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.FlowsheetUO, x, y, tag,,, CreateConnected))

            Case "CAPE-OPEN Unit Operation"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.CapeOpenUO, x, y, tag,,, CreateConnected))

            Case "ChemSep Column"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.CapeOpenUO, x, y, tag,,, CreateConnected, True))

            Case "Digital Gauge"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.DigitalGauge, x, y, tag,,, CreateConnected))

            Case "Analog Gauge"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.AnalogGauge, x, y, tag,,, CreateConnected))

            Case "Level Gauge"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.LevelGauge, x, y, tag,,, CreateConnected))

            Case "PID Controller"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Controller_PID, x, y, tag,,, CreateConnected))

            Case "Python Controller"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Controller_Python, x, y, tag,,, CreateConnected))

            Case "MPC Controller"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Controller_MPC, x, y, tag,,, CreateConnected))

            Case "Input Box"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Input, x, y, tag,,, CreateConnected))

            Case "Switch"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.Switch, x, y, tag,,, CreateConnected))

            Case "Gibbs Reactor (Reaktoro)"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.RCT_GibbsReaktoro, x, y, tag,,, CreateConnected))

            Case "Wind Turbine"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.WindTurbine, x, y, tag,,, CreateConnected))

            Case "Hydroelectric Turbine"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.HydroelectricTurbine, x, y, tag,,, CreateConnected))

            Case "Solar Panel"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.SolarPanel, x, y, tag,,, CreateConnected))

            Case "Water Electrolyzer"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.WaterElectrolyzer, x, y, tag,,, CreateConnected))

            Case "PEM Fuel Cell (Amphlett)"

                Return Me.SimulationObjects(AddObjectToSurface(ObjectType.PEMFuelCell, x, y, tag,,, CreateConnected))

            Case Else

                ' external unit operations (bioreactors, anaerobic digester, etc.) are registered
                ' apart from the built-in names above; resolve one by its name, description or display
                ' name and add it through the External path, like the Windows interface does
                Dim euo As Interfaces.IExternalUnitOperation = ExternalUnitOperations.Values.FirstOrDefault(
                    Function(u) u.Name = typename OrElse u.Description = typename OrElse DirectCast(u, Interfaces.ISimulationObject).GetDisplayName() = typename)

                If euo IsNot Nothing Then
                    Dim inst = DirectCast(Activator.CreateInstance(euo.GetType()), Interfaces.IExternalUnitOperation)
                    Return Me.SimulationObjects(AddObjectToSurface(ObjectType.External, x, y, tag, id, inst, CreateConnected))
                End If

                Return Nothing

        End Select

    End Function


    ''' <summary>Returns a sorted array of all built-in flowsheet object type names that can be passed to <see cref="AddObject(String,Integer,Integer,String,String,Boolean)"/>.</summary>
    ''' <returns>A <see cref="String"/> array of object type display names.</returns>
    Public Function GetAvailableFlowsheetObjectTypeNames() As Array Implements IFlowsheet.GetAvailableFlowsheetObjectTypeNames

        Dim list As New List(Of String)

        list.AddRange({
         "Controller Block",
         "Specification Block",
         "Recycle Block",
         "Information Carrier",
         "Energy Recycle Block",
         "Stream Mixer",
         "Stream Splitter",
         "Pump",
         "Tank",
         "Gas-Liquid Separator",
         "Material Stream",
         "Energy Stream",
         "Compressor",
         "Expander",
         "Heater",
         "Cooler",
         "Pipe Segment",
         "Valve",
         "Conversion Reactor",
         "Equilibrium Reactor",
         "Gibbs Reactor",
         "Plug-Flow Reactor (PFR)",
         "Continuous Stirred Tank Reactor (CSTR)",
         "Heat Exchanger",
         "Shortcut Column",
         "Distillation Column",
         "Absorption Column", "Absorption/Extraction Column",
         "Compound Separator",
         "Solids Separator",
         "Filter",
         "Orifice Plate",
         "Python Script",
         "Spreadsheet",
         "Flowsheet",
         "CAPE-OPEN Unit Operation",
         "Digital Gauge",
         "Analog Gauge",
         "Level Gauge",
         "PID Controller",
         "Python Controller",
         "Input Box",
         "Switch",
         "Air Cooler 2",
         "Gibbs Reactor (Reaktoro)",
         "Wind Turbine",
         "Hydroelectric Turbine",
         "Solar Panel",
         "Water Electrolyzer",
         "PEM Fuel Cell (Amphlett)"})

        list.Sort()

        Return list.ToArray()

    End Function

    ''' <summary>Creates a simulation object by type name at the default position (50, 50) and assigns the given object name.</summary>
    ''' <param name="typename">The display name of the object type.</param>
    ''' <param name="objname">The tag/name to assign to the new object.</param>
    ''' <returns>The newly created <see cref="ISimulationObject"/>, or <c>Nothing</c> if the type name is unrecognised.</returns>
    Public Function AddFlowsheetObject(typename As String, objname As String) As ISimulationObject Implements IFlowsheet.AddFlowsheetObject

        Select Case typename

            Case "Controller Block"

                Return AddObject(ObjectType.OT_Adjust, 50, 50, objname)

            Case "Specification Block"

                Return AddObject(ObjectType.OT_Spec, 50, 50, objname)

            Case "Recycle Block"

                Return AddObject(ObjectType.OT_Recycle, 50, 50, objname)

            Case "Energy Recycle Block"

                Return AddObject(ObjectType.OT_EnergyRecycle, 50, 50, objname)

            Case "Stream Mixer"

                Return AddObject(ObjectType.NodeIn, 50, 50, objname)

            Case "Stream Splitter"

                Return AddObject(ObjectType.NodeOut, 50, 50, objname)

            Case "Pump"

                Return AddObject(ObjectType.Pump, 50, 50, objname)

            Case "Tank"

                Return AddObject(ObjectType.Tank, 50, 50, objname)

            Case "Gas-Liquid Separator"

                Return AddObject(ObjectType.Vessel, 50, 50, objname)

            Case "Material Stream"

                Return AddObject(ObjectType.MaterialStream, 50, 50, objname)

            Case "Energy Stream"

                Return AddObject(ObjectType.EnergyStream, 50, 50, objname)

            Case "Compressor"

                Return AddObject(ObjectType.Compressor, 50, 50, objname)

            Case "Expander"

                Return AddObject(ObjectType.Expander, 50, 50, objname)

            Case "Heater"

                Return AddObject(ObjectType.Heater, 50, 50, objname)

            Case "Cooler"

                Return AddObject(ObjectType.Cooler, 50, 50, objname)

            Case "Pipe Segment"

                Return AddObject(ObjectType.Pipe, 50, 50, objname)

            Case "Valve"

                Return AddObject(ObjectType.Valve, 50, 50, objname)

            Case "Conversion Reactor"

                Return AddObject(ObjectType.RCT_Conversion, 50, 50, objname)

            Case "Equilibrium Reactor"

                Return AddObject(ObjectType.RCT_Equilibrium, 50, 50, objname)

            Case "Gibbs Reactor"

                Return AddObject(ObjectType.RCT_Gibbs, 50, 50, objname)

            Case "Plug-Flow Reactor (PFR)"

                Return AddObject(ObjectType.RCT_PFR, 50, 50, objname)

            Case "Continuous Stirred Tank Reactor (CSTR)"

                Return AddObject(ObjectType.RCT_CSTR, 50, 50, objname)

            Case "Polymerization Reactor"

                Return AddObject(ObjectType.RCT_Polymerization, 50, 50, objname)

            Case "Heat Exchanger"

                Return AddObject(ObjectType.HeatExchanger, 50, 50, objname)

            Case "Shortcut Column"

                Return AddObject(ObjectType.ShortcutColumn, 50, 50, objname)

            Case "Distillation Column"

                Return AddObject(ObjectType.DistillationColumn, 50, 50, objname)

            Case "Absorption Column", "Absorption/Extraction Column"

                Return AddObject(ObjectType.AbsorptionColumn, 50, 50, objname)

            Case "Compound Separator"

                Return AddObject(ObjectType.ComponentSeparator, 50, 50, objname)

            Case "Solids Separator"

                Return AddObject(ObjectType.SolidSeparator, 50, 50, objname)

            Case "Filter"

                Return AddObject(ObjectType.Filter, 50, 50, objname)

            Case "Orifice Plate"

                Return AddObject(ObjectType.OrificePlate, 50, 50, objname)

            Case "Python Script"

                Return AddObject(ObjectType.CustomUO, 50, 50, objname)

            Case "Spreadsheet"

                Return AddObject(ObjectType.ExcelUO, 50, 50, objname)

            Case "Flowsheet"

                Return AddObject(ObjectType.FlowsheetUO, 50, 50, objname)

            Case "CAPE-OPEN Unit Operation"

                Return AddObject(ObjectType.CapeOpenUO, 50, 50, objname)

            Case "Digital Gauge"

                Return AddObject(ObjectType.DigitalGauge, 50, 50, objname)

            Case "Analog Gauge"

                Return AddObject(ObjectType.AnalogGauge, 50, 50, objname)

            Case "Level Gauge"

                Return AddObject(ObjectType.LevelGauge, 50, 50, objname)

            Case "PID Controller"

                Return AddObject(ObjectType.Controller_PID, 50, 50, objname)

            Case "Python Controller"

                Return AddObject(ObjectType.Controller_Python, 50, 50, objname)

            Case "MPC Controller"

                Return AddObject(ObjectType.Controller_MPC, 50, 50, objname)

            Case "Input Box"

                Return AddObject(ObjectType.Input, 50, 50, objname)

            Case "Switch"

                Return AddObject(ObjectType.Switch, 50, 50, objname)

            Case "Gibbs Reactor (Reaktoro)"

                Return AddObject(ObjectType.RCT_GibbsReaktoro, 50, 50, objname)

            Case "Wind Turbine"

                Return AddObject(ObjectType.WindTurbine, 50, 50, objname)

            Case "Hydroelectric Turbine"

                Return AddObject(ObjectType.HydroelectricTurbine, 50, 50, objname)

            Case "Solar Panel"

                Return AddObject(ObjectType.SolarPanel, 50, 50, objname)

            Case "Water Electrolyzer"

                Return AddObject(ObjectType.WaterElectrolyzer, 50, 50, objname)

            Case "PEM Fuel Cell (Amphlett)"

                Return AddObject(ObjectType.PEMFuelCell, 50, 50, objname)

            Case Else

                Return Nothing

        End Select

    End Function


    ''' <summary>
    ''' Low-level method that instantiates the graphic and simulation objects for a given <see cref="ObjectType"/>,
    ''' adds them to the drawing surface and the <see cref="SimulationObjects"/> dictionary, and returns the new object's ID.
    ''' </summary>
    ''' <param name="type">The object type enumeration value.</param>
    ''' <param name="x">The X coordinate on the drawing surface.</param>
    ''' <param name="y">The Y coordinate on the drawing surface.</param>
    ''' <param name="tag">An optional user-visible label.</param>
    ''' <param name="id">An optional explicit unique ID.</param>
    ''' <param name="uoobj">An optional external unit operation instance (used when <paramref name="type"/> is <c>ObjectType.External</c>).</param>
    ''' <param name="CreateConnected">When <c>True</c>, auto-creates and connects stream objects around the new object.</param>
    ''' <returns>The unique ID string of the newly created simulation object.</returns>
    Public Function AddObjectToSurface(type As ObjectType, x As Integer, y As Integer,
                                       Optional tag As String = "",
                                       Optional id As String = "",
                                       Optional uoobj As Interfaces.IExternalUnitOperation = Nothing,
                                       Optional CreateConnected As Boolean = False,
                                       Optional chemsep As Boolean = False) As String

        RegisterSnapshot(SnapshotType.ObjectAddedOrRemoved)

        Dim gObj As GraphicObject = Nothing
        Dim mpx = x '- SplitContainer1.SplitterDistance
        Dim mpy = y '- ToolStripContainer1.TopToolStripPanel.Height

        Dim objindex = (SimulationObjects.Values.Where(Function(o) o.GraphicObject.ObjectType = type).Count + 1).ToString()

        Select Case type

            Case ObjectType.External

                ' the block's own preferred size, as the classic surface does
                Dim pw As Integer = 40, ph As Integer = 40
                Dim pso = TryCast(uoobj, Interfaces.ISimulationObject)
                If pso IsNot Nothing Then
                    If pso.GetPreferredGraphicObjectWidth() > 0 Then pw = CInt(pso.GetPreferredGraphicObjectWidth())
                    If pso.GetPreferredGraphicObjectHeight() > 0 Then ph = CInt(pso.GetPreferredGraphicObjectHeight())
                End If
                Dim myNode As New ExternalUnitOperationGraphic(mpx, mpy, pw, ph)
                myNode.Tag = uoobj.Prefix + objindex
                If tag <> "" Then myNode.Tag = tag
                gObj = myNode
                CheckTag(gObj)
                gObj.Name = Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                DirectCast(uoobj, Interfaces.ISimulationObject).Name = gObj.Name
                GraphicObjects.Add(gObj.Name, myNode)
                DirectCast(uoobj, Interfaces.ISimulationObject).GraphicObject = myNode
                'the external graphic builds its connectors through its owner; without the owner set
                'here a headless creation (automation, fluent API) got an object with no ports
                myNode.Owner = uoobj
                myNode.CreateConnectors(0, 0)
                SimulationObjects.Add(myNode.Name, uoobj)

            Case ObjectType.Switch

                Dim myGobj As New SwitchGraphic(mpx, mpy, 50, 40)
                myGobj.Tag = "SW-" + objindex
                If tag <> "" Then myGobj.Tag = tag
                gObj = myGobj
                CheckTag(gObj)
                gObj.Name = "SW-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myGobj)
                Dim myObj As UnitOperations.UnitOperations.Switch = New UnitOperations.UnitOperations.Switch(gObj.Name, "")
                myObj.GraphicObject = myGobj
                SimulationObjects.Add(myGobj.Name, myObj)

            Case ObjectType.Input

                Dim myGobj As New InputGraphic(mpx, mpy, 50, 25)
                myGobj.Tag = "IN-" + objindex
                If tag <> "" Then myGobj.Tag = tag
                gObj = myGobj
                CheckTag(gObj)
                gObj.Name = "IN-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myGobj)
                Dim myObj As Input = New Input(gObj.Name, "")
                myObj.GraphicObject = myGobj
                SimulationObjects.Add(myGobj.Name, myObj)

                GraphicObjectControlPanelModeEditors.SetInputDelegate(myGobj, myObj)

            Case ObjectType.Controller_PID

                Dim myGobj As New PIDControllerGraphic(mpx, mpy, 50, 50)
                myGobj.Tag = "PID-" + objindex
                If tag <> "" Then myGobj.Tag = tag
                gObj = myGobj
                CheckTag(gObj)
                gObj.Name = "PID-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myGobj)
                Dim myObj As PIDController = New PIDController(gObj.Name, "")
                myObj.GraphicObject = myGobj
                SimulationObjects.Add(myGobj.Name, myObj)

                GraphicObjectControlPanelModeEditors.SetPIDDelegate(myGobj, myObj)

            Case ObjectType.Controller_Python

                Dim myGobj As New PythonControllerGraphic(mpx, mpy, 50, 50)
                myGobj.Tag = "PC-" + objindex
                If tag <> "" Then myGobj.Tag = tag
                gObj = myGobj
                CheckTag(gObj)
                gObj.Name = "PC-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myGobj)
                Dim myObj As PythonController = New PythonController(gObj.Name, "")
                myObj.GraphicObject = myGobj
                SimulationObjects.Add(myGobj.Name, myObj)

            Case ObjectType.Controller_MPC

                Dim myGobj As New MPCControllerGraphic(mpx, mpy, 50, 50)
                myGobj.Tag = "MPC-" + objindex
                If tag <> "" Then myGobj.Tag = tag
                gObj = myGobj
                CheckTag(gObj)
                gObj.Name = "MPC-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myGobj)
                Dim myObj As New MPCController(gObj.Name, "")
                myObj.GraphicObject = myGobj
                SimulationObjects.Add(myGobj.Name, myObj)

            Case ObjectType.LevelGauge

                Dim myGobj As New LevelGaugeGraphic(mpx, mpy, 40, 70)
                myGobj.Tag = "LG-" + objindex
                If tag <> "" Then myGobj.Tag = tag
                gObj = myGobj
                CheckTag(gObj)
                gObj.Name = "LG-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myGobj)
                Dim myObj As LevelGauge = New LevelGauge(gObj.Name, "")
                myObj.GraphicObject = myGobj
                SimulationObjects.Add(myGobj.Name, myObj)

            Case ObjectType.DigitalGauge

                Dim myGobj As New DigitalGaugeGraphic(mpx, mpy, 40, 20)
                myGobj.Tag = "DG-" + objindex
                If tag <> "" Then myGobj.Tag = tag
                gObj = myGobj
                CheckTag(gObj)
                gObj.Name = "DG-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myGobj)
                Dim myObj As DigitalGauge = New DigitalGauge(gObj.Name, "")
                myObj.GraphicObject = myGobj
                SimulationObjects.Add(myGobj.Name, myObj)

            Case ObjectType.AnalogGauge

                Dim myGobj As New AnalogGaugeGraphic(mpx, mpy, 50, 50)
                myGobj.Tag = "AG-" + objindex
                If tag <> "" Then myGobj.Tag = tag
                gObj = myGobj
                CheckTag(gObj)
                gObj.Name = "AG-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myGobj)
                Dim myObj As AnalogGauge = New AnalogGauge(gObj.Name, "")
                myObj.GraphicObject = myGobj
                SimulationObjects.Add(myGobj.Name, myObj)

            Case ObjectType.OT_Adjust

                Dim myNode As New AdjustGraphic(mpx, mpy, 20, 20)
                myNode.LineWidth = 2
                myNode.Fill = True
                myNode.Tag = "C-" + objindex
                If tag <> "" Then myNode.Tag = tag
                gObj = myNode
                CheckTag(gObj)
                gObj.Name = "AJ-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myNode)
                Dim myADJ As Adjust = New Adjust(myNode.Name, "Ajuste")
                myADJ.GraphicObject = myNode
                SimulationObjects.Add(myNode.Name, myADJ)

            Case ObjectType.OT_Spec

                Dim myNode As New SpecGraphic(mpx, mpy, 20, 20)
                myNode.LineWidth = 2
                myNode.Fill = True
                myNode.Tag = "SP-" + objindex
                If tag <> "" Then myNode.Tag = tag
                gObj = myNode
                CheckTag(gObj)
                gObj.Name = "ES-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myNode)
                Dim myADJ As Spec = New Spec(myNode.Name, "Especificao")
                myADJ.GraphicObject = myNode
                SimulationObjects.Add(myNode.Name, myADJ)

            Case ObjectType.OT_InformationCarrier

                Dim myNode As New InformationCarrierGraphic(mpx, mpy, 20, 20)
                myNode.LineWidth = 2
                myNode.Fill = True
                myNode.Tag = "IC-" + objindex
                If tag <> "" Then myNode.Tag = tag
                gObj = myNode
                CheckTag(gObj)
                gObj.Name = "IC-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myNode)
                Dim myIC As New InformationCarrier(myNode.Name, "Information Carrier")
                myIC.GraphicObject = myNode
                SimulationObjects.Add(myNode.Name, myIC)

            Case ObjectType.OT_Recycle

                Dim myNode As New RecycleGraphic(mpx, mpy, 20, 20)
                myNode.LineWidth = 2
                myNode.Fill = True
                myNode.Tag = "R-" + objindex
                If tag <> "" Then myNode.Tag = tag
                gObj = myNode
                CheckTag(gObj)
                gObj.Name = "REC-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myNode)
                Dim myADJ As Recycle = New Recycle(myNode.Name, "Reciclo")
                myADJ.GraphicObject = myNode
                SimulationObjects.Add(myNode.Name, myADJ)

            Case ObjectType.OT_EnergyRecycle

                Dim myNode As New EnergyRecycleGraphic(mpx, mpy, 20, 20)
                myNode.LineWidth = 2
                myNode.Fill = True
                myNode.Tag = "ER-" + objindex
                If tag <> "" Then myNode.Tag = tag
                gObj = myNode
                CheckTag(gObj)
                gObj.Name = "EREC-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myNode)
                Dim myADJ As EnergyRecycle = New EnergyRecycle(myNode.Name, "EnergyRecycle")
                myADJ.GraphicObject = myNode
                SimulationObjects.Add(myNode.Name, myADJ)

            Case ObjectType.NodeIn, ObjectType.Mixer

                Dim myNode As New MixerGraphic(mpx, mpy, 20, 20)
                myNode.LineWidth = 2
                myNode.Fill = True
                myNode.Tag = "MIX-" + objindex
                If tag <> "" Then myNode.Tag = tag
                gObj = myNode
                CheckTag(gObj)
                gObj.Name = "MIST-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myNode)
                Dim myCOMIX As Mixer = New Mixer(myNode.Name, "Misturador")
                myCOMIX.GraphicObject = myNode
                SimulationObjects.Add(myNode.Name, myCOMIX)

            Case ObjectType.NodeOut, ObjectType.Splitter

                Dim myNodeo As New SplitterGraphic(mpx, mpy, 20, 20)
                myNodeo.LineWidth = 2
                myNodeo.Fill = True
                myNodeo.Tag = "SPL-" + objindex
                If tag <> "" Then myNodeo.Tag = tag
                gObj = myNodeo
                CheckTag(gObj)
                gObj.Name = "DIV-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myNodeo)
                'OBJETO DWSIM
                Dim myCOSP As UnitOperations.UnitOperations.Splitter = New UnitOperations.UnitOperations.Splitter(myNodeo.Name, "Divisor")
                myCOSP.GraphicObject = myNodeo
                SimulationObjects.Add(myNodeo.Name, myCOSP)

            Case ObjectType.Pump

                Dim myPump As New PumpGraphic(mpx, mpy, 25, 25)
                If FlowsheetOptions.FlowsheetColorTheme = 2 Then
                    myPump.SetSize(New SKSize(40, 40))
                End If
                myPump.LineWidth = 2
                myPump.Fill = True
                myPump.Tag = "PUMP-" + objindex
                If tag <> "" Then myPump.Tag = tag
                gObj = myPump
                CheckTag(gObj)
                gObj.Name = "BB-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myPump)
                'OBJETO DWSIM
                Dim myCOSP As Pump = New Pump(myPump.Name, "Bomba")
                myCOSP.GraphicObject = myPump
                SimulationObjects.Add(myPump.Name, myCOSP)

            Case ObjectType.Tank

                Dim myTank As New TankGraphic(mpx, mpy, 50, 50)
                myTank.LineWidth = 2
                myTank.Fill = True
                myTank.Tag = "TANK-" + objindex
                If tag <> "" Then myTank.Tag = tag
                gObj = myTank
                CheckTag(gObj)
                gObj.Name = "TQ-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myTank)
                'OBJETO DWSIM
                Dim myCOTK As Tank = New Tank(myTank.Name, "Tanque")
                myCOTK.GraphicObject = myTank
                SimulationObjects.Add(myTank.Name, myCOTK)

            Case ObjectType.Vessel

                Dim myVessel As New VesselGraphic(mpx, mpy, 50, 50)
                If FlowsheetOptions.FlowsheetColorTheme = 2 Then
                    myVessel.SetSize(New SKSize(70, 60))
                End If
                myVessel.LineWidth = 2
                myVessel.Fill = True
                myVessel.Tag = "V-" + objindex
                If tag <> "" Then myVessel.Tag = tag
                gObj = myVessel
                CheckTag(gObj)
                gObj.Name = "SEP-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myVessel)
                'OBJETO DWSIM
                Dim myCOVESSEL As Vessel = New Vessel(myVessel.Name, "VasoSeparadorGL")
                myCOVESSEL.GraphicObject = myVessel
                SimulationObjects.Add(myVessel.Name, myCOVESSEL)

            Case ObjectType.MaterialStream

                Dim myMStr As New MaterialStreamGraphic(mpx, mpy, 20, 20)
                myMStr.LineWidth = 2
                myMStr.Fill = True
                myMStr.Tag = objindex
                If tag <> "" Then myMStr.Tag = tag
                gObj = myMStr
                CheckTag(gObj)
                gObj.Name = "MAT-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myMStr)
                'OBJETO DWSIM
                Dim myCOMS As Thermodynamics.Streams.MaterialStream = New Thermodynamics.Streams.MaterialStream(myMStr.Name, "CorrentedeMatria", Me, Nothing)
                myCOMS.GraphicObject = myMStr
                AddCompoundsToMaterialStream(myCOMS)
                SimulationObjects.Add(myCOMS.Name, myCOMS)

            Case ObjectType.EnergyStream

                Dim myMStr As New EnergyStreamGraphic(mpx, mpy, 20, 20)
                myMStr.LineWidth = 2
                myMStr.Fill = True
                myMStr.Tag = "E" + objindex
                If tag <> "" Then myMStr.Tag = tag
                gObj = myMStr
                CheckTag(gObj)
                gObj.Name = "EN-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myMStr)
                'OBJETO DWSIM
                Dim myCOES As EnergyStream = New EnergyStream(myMStr.Name, "CorrentedeEnergia")
                myCOES.GraphicObject = myMStr
                SimulationObjects.Add(myCOES.Name, myCOES)

            Case ObjectType.Compressor

                Dim myComp As New CompressorGraphic(mpx, mpy, 25, 25)
                If FlowsheetOptions.FlowsheetColorTheme = 2 Then
                    myComp.SetSize(New SKSize(50, 50))
                End If
                myComp.LineWidth = 2
                myComp.Fill = True
                myComp.Tag = "C-" + objindex
                If tag <> "" Then myComp.Tag = tag
                gObj = myComp
                CheckTag(gObj)
                gObj.Name = "COMP-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myComp)
                'OBJETO DWSIM
                Dim myCOCP As Compressor = New Compressor(myComp.Name, "CompressorAdiabtico")
                myCOCP.GraphicObject = myComp
                SimulationObjects.Add(myComp.Name, myCOCP)

            Case ObjectType.Expander

                Dim myComp As New TurbineGraphic(mpx, mpy, 25, 25)
                If FlowsheetOptions.FlowsheetColorTheme = 2 Then
                    myComp.SetSize(New SKSize(50, 50))
                End If
                myComp.LineWidth = 2
                myComp.Fill = True
                myComp.Tag = "X-" + objindex
                If tag <> "" Then myComp.Tag = tag
                gObj = myComp
                gObj.Name = "TURB-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myComp)
                'OBJETO DWSIM
                Dim myCOCP As Expander = New Expander(myComp.Name, "TurbinaAdiabtica")
                myCOCP.GraphicObject = myComp
                SimulationObjects.Add(myComp.Name, myCOCP)

            Case ObjectType.Cooler

                Dim myCool As New CoolerGraphic(mpx, mpy, 25, 25)
                myCool.LineWidth = 2
                myCool.Fill = True
                myCool.Tag = "CL-" + objindex
                If tag <> "" Then myCool.Tag = tag
                gObj = myCool
                CheckTag(gObj)
                gObj.Name = "RESF-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myCool)
                'OBJETO DWSIM
                Dim myCOCL As Cooler = New Cooler(myCool.Name, "Resfriador")
                myCOCL.GraphicObject = myCool
                SimulationObjects.Add(myCool.Name, myCOCL)

            Case ObjectType.Heater

                Dim myHeat As New HeaterGraphic(mpx, mpy, 25, 25)
                myHeat.LineWidth = 2
                myHeat.Fill = True
                myHeat.Tag = "HT-" + objindex
                If tag <> "" Then myHeat.Tag = tag
                gObj = myHeat
                CheckTag(gObj)
                gObj.Name = "AQ-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myHeat)
                'OBJETO DWSIM
                Dim myCOCL As Heater = New Heater(myHeat.Name, "Aquecedor")
                myCOCL.GraphicObject = myHeat
                SimulationObjects.Add(myHeat.Name, myCOCL)

            Case ObjectType.Pipe

                Dim myPipe As New PipeSegmentGraphic(mpx, mpy, 50, 10)
                If FlowsheetOptions.FlowsheetColorTheme = 2 Then
                    myPipe.SetSize(New SKSize(50, 20))
                End If
                myPipe.LineWidth = 2
                myPipe.Fill = True
                myPipe.Tag = "PIPE-" + objindex
                If tag <> "" Then myPipe.Tag = tag
                gObj = myPipe
                CheckTag(gObj)
                gObj.Name = "TUB-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myPipe)
                'OBJETO DWSIM
                Dim myCOPIPE As Pipe = New Pipe(myPipe.Name, "Tubulao")
                myCOPIPE.GraphicObject = myPipe
                SimulationObjects.Add(myPipe.Name, myCOPIPE)

            Case ObjectType.Valve

                Dim myValve As New ValveGraphic(mpx, mpy, 20, 20)
                Dim myPipe As New PipeSegmentGraphic(mpx, mpy, 50, 10)
                If FlowsheetOptions.FlowsheetColorTheme = 2 Then
                    myValve.SetSize(New SKSize(30, 30))
                End If
                myValve.LineWidth = 2
                myValve.Fill = True
                myValve.Tag = "VALVE-" + objindex
                If tag <> "" Then myValve.Tag = tag
                gObj = myValve
                CheckTag(gObj)
                gObj.Name = "VALV-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myValve)
                'OBJETO DWSIM
                Dim myCOVALVE As Valve = New Valve(myValve.Name, "Vlvula")
                myCOVALVE.GraphicObject = myValve
                SimulationObjects.Add(myValve.Name, myCOVALVE)

            Case ObjectType.RCT_Conversion

                Dim myRconv As New ConversionReactorGraphic(mpx, mpy, 50, 50)
                myRconv.LineWidth = 2
                myRconv.Fill = True
                myRconv.Tag = "RCONV-" + objindex
                If tag <> "" Then myRconv.Tag = tag
                gObj = myRconv
                gObj.Name = "RC-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myRconv)
                'OBJETO DWSIM
                Dim myCORCONV As Reactor_Conversion = New Reactor_Conversion(myRconv.Name, "ReatorConversao")
                myCORCONV.GraphicObject = myRconv
                SimulationObjects.Add(myRconv.Name, myCORCONV)

            Case ObjectType.RCT_Equilibrium

                Dim myReq As New EquilibriumReactorGraphic(mpx, mpy, 50, 50)
                myReq.LineWidth = 2
                myReq.Fill = True
                myReq.Tag = "REQ-" + objindex
                If tag <> "" Then myReq.Tag = tag
                gObj = myReq
                CheckTag(gObj)
                gObj.Name = "RE-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myReq)
                'OBJETO DWSIM
                Dim myCOREQ As Reactor_Equilibrium = New Reactor_Equilibrium(myReq.Name, "ReatorEquilibrio")
                myCOREQ.GraphicObject = myReq
                SimulationObjects.Add(myReq.Name, myCOREQ)

            Case ObjectType.RCT_Gibbs

                Dim myRgibbs As New GibbsReactorGraphic(mpx, mpy, 50, 50)
                myRgibbs.LineWidth = 2
                myRgibbs.Fill = True
                myRgibbs.Tag = "RGIBBS-" + objindex
                If tag <> "" Then myRgibbs.Tag = tag
                gObj = myRgibbs
                gObj.Name = "RG-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myRgibbs)
                'OBJETO DWSIM
                Dim myCORGIBBS As Reactor_Gibbs = New Reactor_Gibbs(myRgibbs.Name, "ReatorGibbs")
                myCORGIBBS.GraphicObject = myRgibbs
                SimulationObjects.Add(myRgibbs.Name, myCORGIBBS)

            Case ObjectType.RCT_CSTR

                Dim myRcstr As New CSTRGraphic(mpx, mpy, 50, 50)
                myRcstr.LineWidth = 2
                myRcstr.Fill = True
                myRcstr.Tag = "CSTR-" + objindex
                If tag <> "" Then myRcstr.Tag = tag
                gObj = myRcstr
                CheckTag(gObj)
                gObj.Name = "CSTR-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myRcstr)
                'OBJETO DWSIM
                Dim myCORCSTR As Reactor_CSTR = New Reactor_CSTR(myRcstr.Name, "ReatorCSTR")
                myCORCSTR.GraphicObject = myRcstr
                SimulationObjects.Add(myRcstr.Name, myCORCSTR)

            Case ObjectType.RCT_Polymerization

                Dim myRpoly As New PolymerizationGraphic(mpx, mpy, 50, 50)
                myRpoly.LineWidth = 2
                myRpoly.Fill = True
                myRpoly.Tag = "POLY-" + objindex
                If tag <> "" Then myRpoly.Tag = tag
                gObj = myRpoly
                CheckTag(gObj)
                gObj.Name = "POLY-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myRpoly)
                Dim myCORPOLY As Reactor_Polymerization = New Reactor_Polymerization(myRpoly.Name, "Polymerization Reactor")
                myCORPOLY.GraphicObject = myRpoly
                SimulationObjects.Add(myRpoly.Name, myCORPOLY)

            Case ObjectType.RCT_PFR

                Dim myRpfr As New PFRGraphic(mpx, mpy, 70, 20)
                myRpfr.LineWidth = 2
                myRpfr.Fill = True
                myRpfr.Tag = "PFR-" + objindex
                If tag <> "" Then myRpfr.Tag = tag
                gObj = myRpfr
                CheckTag(gObj)
                gObj.Name = "PFR-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myRpfr)
                'OBJETO DWSIM
                Dim myCOPFR As Reactor_PFR = New Reactor_PFR(myRpfr.Name, "ReatorPFR")
                myCOPFR.GraphicObject = myRpfr
                SimulationObjects.Add(myRpfr.Name, myCOPFR)

            Case ObjectType.HeatExchanger

                Dim myHeatExchanger As New HeatExchangerGraphic(mpx, mpy, 30, 30)
                If FlowsheetOptions.FlowsheetColorTheme = 2 Then
                    myHeatExchanger.SetSize(New SKSize(60, 60))
                End If
                myHeatExchanger.LineWidth = 2
                myHeatExchanger.Fill = True
                myHeatExchanger.Tag = "HX-" + objindex
                If tag <> "" Then myHeatExchanger.Tag = tag
                gObj = myHeatExchanger
                CheckTag(gObj)
                gObj.Name = "HE-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myHeatExchanger)
                'OBJETO DWSIM
                Dim myCOHE As HeatExchanger = New HeatExchanger(myHeatExchanger.Name, "HeatExchanger")
                myCOHE.GraphicObject = myHeatExchanger
                SimulationObjects.Add(myHeatExchanger.Name, myCOHE)

            Case ObjectType.ShortcutColumn

                Dim mySC As New ShortcutColumnGraphic(mpx, mpy, 144, 180)
                mySC.LineWidth = 2
                mySC.Fill = True
                mySC.Tag = "SCOL-" + objindex
                If tag <> "" Then mySC.Tag = tag
                gObj = mySC
                gObj.Name = "SC-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, mySC)
                'OBJETO DWSIM
                Dim myCOSC As ShortcutColumn = New ShortcutColumn(mySC.Name, "ShortcutColumn")
                myCOSC.GraphicObject = mySC
                SimulationObjects.Add(mySC.Name, myCOSC)

            Case ObjectType.DistillationColumn

                Dim mySC As New RigorousColumnGraphic(mpx, mpy, 144, 180)
                mySC.LineWidth = 2
                mySC.Fill = True
                mySC.Tag = "DCOL-" + objindex
                If tag <> "" Then mySC.Tag = tag
                gObj = mySC
                CheckTag(gObj)
                gObj.Name = "DC-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, mySC)
                'OBJETO DWSIM
                Dim myCOSC As DistillationColumn = New DistillationColumn(mySC.Name, "DistillationColumn", Me)
                myCOSC.GraphicObject = mySC
                SimulationObjects.Add(mySC.Name, myCOSC)

            Case ObjectType.AbsorptionColumn

                Dim mySC As New AbsorptionColumnGraphic(mpx, mpy, 144, 180)
                mySC.LineWidth = 2
                mySC.Fill = True
                mySC.Tag = "ABS-" + objindex
                If tag <> "" Then mySC.Tag = tag
                gObj = mySC
                gObj.Name = "ABS-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, mySC)
                'OBJETO DWSIM
                Dim myCOSC As AbsorptionColumn = New AbsorptionColumn(mySC.Name, "AbsorptionColumn", Me)
                myCOSC.GraphicObject = mySC
                SimulationObjects.Add(mySC.Name, myCOSC)

            Case ObjectType.ComponentSeparator

                Dim myCSep As New ComponentSeparatorGraphic(mpx, mpy, 50, 50)
                myCSep.LineWidth = 2
                myCSep.Fill = True
                myCSep.Tag = "CS-" + objindex
                If tag <> "" Then myCSep.Tag = tag
                gObj = myCSep
                CheckTag(gObj)
                gObj.Name = "CS-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myCSep)
                'OBJETO DWSIM
                Dim myCOCSEP As ComponentSeparator = New ComponentSeparator(myCSep.Name, "ComponentSeparator")
                myCOCSEP.GraphicObject = myCSep
                SimulationObjects.Add(myCSep.Name, myCOCSEP)

            Case ObjectType.SolidSeparator

                Dim myCSep As New SolidsSeparatorGraphic(mpx, mpy, 50, 50)
                myCSep.LineWidth = 2
                myCSep.Fill = True
                myCSep.Tag = "SS-" + objindex
                If tag <> "" Then myCSep.Tag = tag
                gObj = myCSep
                gObj.Name = "SS-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myCSep)
                'OBJETO DWSIM
                Dim myCOCSEP As SolidsSeparator = New SolidsSeparator(myCSep.Name, "SolidsSeparator")
                myCOCSEP.GraphicObject = myCSep
                SimulationObjects.Add(myCSep.Name, myCOCSEP)

            Case ObjectType.Filter

                Dim myCSep As New FilterGraphic(mpx, mpy, 50, 50)
                myCSep.LineWidth = 2
                myCSep.Fill = True
                myCSep.Tag = "FLT-" + objindex
                If tag <> "" Then myCSep.Tag = tag
                gObj = myCSep
                CheckTag(gObj)
                gObj.Name = "FT-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myCSep)
                'OBJETO DWSIM
                Dim myCOCSEP As Filter = New Filter(myCSep.Name, "Filter")
                myCOCSEP.GraphicObject = myCSep
                SimulationObjects.Add(myCSep.Name, myCOCSEP)

            Case ObjectType.OrificePlate

                Dim myOPL As New OrificePlateGraphic(mpx, mpy, 25, 25)
                myOPL.LineWidth = 2
                myOPL.Fill = True
                myOPL.Tag = "OP-" + objindex
                If tag <> "" Then myOPL.Tag = tag
                gObj = myOPL
                CheckTag(gObj)
                gObj.Name = "OP-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myOPL)
                'OBJETO DWSIM
                Dim myCOOPL As OrificePlate = New OrificePlate(myOPL.Name, "OrificePlate")
                myCOOPL.GraphicObject = myOPL
                SimulationObjects.Add(myOPL.Name, myCOOPL)

            Case ObjectType.CustomUO

                Dim myCUO As New ScriptGraphic(mpx, mpy, 25, 25)
                myCUO.LineWidth = 2
                myCUO.Fill = True
                myCUO.Tag = "CUSTOM-" + objindex
                If tag <> "" Then myCUO.Tag = tag
                gObj = myCUO
                CheckTag(gObj)
                gObj.Name = "UO-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myCUO)
                'OBJETO DWSIM
                Dim myCOCUO As CustomUO = New CustomUO(myCUO.Name, "CustomUnitOp")
                myCOCUO.GraphicObject = myCUO
                SimulationObjects.Add(myCUO.Name, myCOCUO)

            Case ObjectType.ExcelUO

                Dim myEUO As New SpreadsheetGraphic(mpx, mpy, 25, 25)
                myEUO.LineWidth = 2
                myEUO.Fill = True
                myEUO.Tag = "SHEET-" + objindex
                If tag <> "" Then myEUO.Tag = tag
                gObj = myEUO
                CheckTag(gObj)
                gObj.Name = "EXL-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myEUO)
                'OBJETO DWSIM
                Dim myCOEUO As ExcelUO = New ExcelUO(myEUO.Name, "ExcelUnitOp")
                myCOEUO.GraphicObject = myEUO
                SimulationObjects.Add(myEUO.Name, myCOEUO)

            Case ObjectType.FlowsheetUO

                Dim myEUO As New FlowsheetGraphic(mpx, mpy, 25, 25)
                myEUO.LineWidth = 2
                myEUO.Fill = True
                myEUO.Tag = "FS-" + objindex
                If tag <> "" Then myEUO.Tag = tag
                gObj = myEUO
                CheckTag(gObj)
                gObj.Name = "FS-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                GraphicObjects.Add(gObj.Name, myEUO)
                'OBJETO DWSIM
                Dim myCOEUO As UnitOperations.UnitOperations.Flowsheet = New UnitOperations.UnitOperations.Flowsheet(myEUO.Name, "FlowsheetUnitOp")
                myCOEUO.GraphicObject = myEUO
                SimulationObjects.Add(myEUO.Name, myCOEUO)

            Case ObjectType.CapeOpenUO

                Dim myCUO As New CAPEOPENGraphic(mpx, mpy, 40, 40)
                myCUO.LineWidth = 2
                myCUO.Fill = True
                myCUO.Tag = "CO-" + objindex
                If tag <> "" Then myCUO.Tag = tag
                gObj = myCUO
                CheckTag(gObj)
                gObj.Name = "COUO-" & Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                If chemsep Then
                    If tag = "" Then gObj.Tag = "CSCOL-" + objindex
                    DirectCast(gObj, CAPEOPENGraphic).ChemSep = True
                    gObj.Width = 144
                    gObj.Height = 180
                End If
                GraphicObjects.Add(gObj.Name, myCUO)
                Dim myCOCUO As CapeOpenUO = New CapeOpenUO(myCUO.Name, "CapeOpenUnitOperation", gObj, chemsep)
                myCOCUO.GraphicObject = myCUO
                SimulationObjects.Add(myCUO.Name, myCOCUO)

            Case ObjectType.RCT_GibbsReaktoro

                Dim fsobj = New Reactor_ReaktoroGibbs()
                Dim grobj As New ExternalUnitOperationGraphic(mpx, mpy, 40, 40)
                grobj.Tag = "RGIBBSR-" + objindex
                If tag <> "" Then grobj.Tag = tag
                gObj = grobj
                CheckTag(gObj)
                gObj.Name = Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                DirectCast(fsobj, Interfaces.ISimulationObject).Name = gObj.Name
                GraphicObjects.Add(gObj.Name, grobj)
                DirectCast(fsobj, Interfaces.ISimulationObject).GraphicObject = grobj
                grobj.CreateConnectors(0, 0)
                SimulationObjects.Add(grobj.Name, fsobj)

            Case ObjectType.WindTurbine

                Dim fsobj = New WindTurbine()
                Dim grobj As New ExternalUnitOperationGraphic(mpx, mpy, 40, 40)
                grobj.Tag = "WT-" + objindex
                If tag <> "" Then grobj.Tag = tag
                gObj = grobj
                CheckTag(gObj)
                gObj.Name = Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                DirectCast(fsobj, Interfaces.ISimulationObject).Name = gObj.Name
                GraphicObjects.Add(gObj.Name, grobj)
                DirectCast(fsobj, Interfaces.ISimulationObject).GraphicObject = grobj
                grobj.CreateConnectors(0, 0)
                SimulationObjects.Add(grobj.Name, fsobj)

            Case ObjectType.HydroelectricTurbine

                Dim fsobj = New HydroelectricTurbine()
                Dim grobj As New ExternalUnitOperationGraphic(mpx, mpy, 40, 40)
                grobj.Tag = "HYT-" + objindex
                If tag <> "" Then grobj.Tag = tag
                gObj = grobj
                CheckTag(gObj)
                gObj.Name = Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                DirectCast(fsobj, Interfaces.ISimulationObject).Name = gObj.Name
                GraphicObjects.Add(gObj.Name, grobj)
                DirectCast(fsobj, Interfaces.ISimulationObject).GraphicObject = grobj
                grobj.CreateConnectors(0, 0)
                SimulationObjects.Add(grobj.Name, fsobj)

            Case ObjectType.PEMFuelCell

                Dim fsobj = New PEMFC_Amphlett()
                Dim grobj As New ExternalUnitOperationGraphic(mpx, mpy, 40, 40)
                grobj.Tag = "PEMFC-" + objindex
                If tag <> "" Then grobj.Tag = tag
                gObj = grobj
                CheckTag(gObj)
                gObj.Name = Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                DirectCast(fsobj, Interfaces.ISimulationObject).Name = gObj.Name
                GraphicObjects.Add(gObj.Name, grobj)
                DirectCast(fsobj, Interfaces.ISimulationObject).GraphicObject = grobj
                grobj.CreateConnectors(0, 0)
                SimulationObjects.Add(grobj.Name, fsobj)

            Case ObjectType.SolarPanel

                Dim fsobj = New SolarPanel()
                Dim grobj As New ExternalUnitOperationGraphic(mpx, mpy, 40, 40)
                grobj.Tag = "SP-" + objindex
                If tag <> "" Then grobj.Tag = tag
                gObj = grobj
                CheckTag(gObj)
                gObj.Name = Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                DirectCast(fsobj, Interfaces.ISimulationObject).Name = gObj.Name
                GraphicObjects.Add(gObj.Name, grobj)
                DirectCast(fsobj, Interfaces.ISimulationObject).GraphicObject = grobj
                grobj.CreateConnectors(0, 0)
                SimulationObjects.Add(grobj.Name, fsobj)

            Case ObjectType.WaterElectrolyzer

                Dim fsobj = New WaterElectrolyzer()
                Dim grobj As New ExternalUnitOperationGraphic(mpx, mpy, 40, 40)
                grobj.Tag = "WELEC-" + objindex
                If tag <> "" Then grobj.Tag = tag
                gObj = grobj
                CheckTag(gObj)
                gObj.Name = Guid.NewGuid.ToString
                If id <> "" Then gObj.Name = id
                DirectCast(fsobj, Interfaces.ISimulationObject).Name = gObj.Name
                GraphicObjects.Add(gObj.Name, grobj)
                DirectCast(fsobj, Interfaces.ISimulationObject).GraphicObject = grobj
                grobj.CreateConnectors(0, 0)
                SimulationObjects.Add(grobj.Name, fsobj)

        End Select

        If Not gObj Is Nothing Then
            gObj.Flowsheet = Me
            gObj.PositionConnectors()
            gObj.Owner = SimulationObjects(gObj.Name)
            'External unit operations are identified by the graphic's description when the
            'file is loaded back; only Draw() sets it, so a headless save leaves it empty
            'and the saved connectors cannot be restored.
            Dim extowner = TryCast(gObj.Owner, Interfaces.IExternalUnitOperation)
            If extowner IsNot Nothing AndAlso String.IsNullOrEmpty(gObj.Description) Then
                gObj.Description = extowner.Description
            End If
            SimulationObjects(gObj.Name).SetFlowsheet(Me)
            'The external graphic builds its ports through its owner. The clean-energy blocks and the
            'Reaktoro reactor call CreateConnectors before the owner is assigned above, so a headless
            'creation (automation, fluent API) left them with no ports. Build them now; the owners'
            'CreateConnectors reuse the ports that already exist, so this never duplicates them.
            If extowner IsNot Nothing AndAlso TypeOf gObj Is ExternalUnitOperationGraphic Then
                gObj.CreateConnectors(0, 0)
            End If
            FlowsheetSurface.AddObject(gObj)
        End If

        If CreateConnected Then
            Try
                If FlowsheetOptions.AddObjectsWithStreams = 1 Then
                    AddConnectedObjects(SimulationObjects(gObj.Name), 1)
                    UpdateInterface()
                End If
                If FlowsheetOptions.AddObjectsWithStreams = 2 Then
                    AddConnectedObjects(SimulationObjects(gObj.Name), 2)
                    AddConnectedObjects(SimulationObjects(gObj.Name), 1)
                    UpdateInterface()
                End If
            Catch ex As Exception
            End Try
        End If

        Return gObj.Name

    End Function

    ''' <summary>
    ''' Automatically creates and connects material/energy streams around the specified object according to the given scheme.
    ''' </summary>
    ''' <param name="obj">The simulation object to wire up.</param>
    ''' <param name="scheme">
    ''' Connection scheme:
    ''' <c>1</c> - create and connect new streams;
    ''' <c>2</c> - reuse nearby unconnected streams where possible.
    ''' </param>
    Public Sub AddConnectedObjects(obj As Interfaces.ISimulationObject, scheme As Integer)

        Dim x = obj.GraphicObject.X
        Dim y = obj.GraphicObject.Y
        Dim w = obj.GraphicObject.Width
        Dim h = obj.GraphicObject.Height

        Dim gobj = obj.GraphicObject

        Dim mstrs = FlowsheetSurface.FindObjectsAtBounds(x - 250, y - 250, 500, 500).Where(Function(o) o.ObjectType = ObjectType.MaterialStream).ToList()
        Dim mstrsI = FlowsheetSurface.FindObjectsAtBounds(x - 250, y - 250, 250, 500).Where(Function(o) o.ObjectType = ObjectType.MaterialStream And Not o.OutputConnectors(0).IsAttached).ToList()
        Dim mstrsO = FlowsheetSurface.FindObjectsAtBounds(x + w, y - 250, 250, 500).Where(Function(o) o.ObjectType = ObjectType.MaterialStream And Not o.InputConnectors(0).IsAttached).ToList()
        Dim estrs = FlowsheetSurface.FindObjectsAtBounds(x - 250, y - 250, 500, 500).Where(Function(o) o.ObjectType = ObjectType.EnergyStream).ToList()
        Dim estrsI = FlowsheetSurface.FindObjectsAtBounds(x - 250, y - 250, 250, 500).Where(Function(o) o.ObjectType = ObjectType.EnergyStream And Not o.OutputConnectors(0).IsAttached).ToList()
        Dim estrsO = FlowsheetSurface.FindObjectsAtBounds(x + w, y - 250, 250, 500).Where(Function(o) o.ObjectType = ObjectType.EnergyStream And Not o.InputConnectors(0).IsAttached).ToList()

        Dim uosI = FlowsheetSurface.FindObjectsAtBounds(x - 250, y - 250, 250, 500).Where(Function(o) o.ObjectType <> ObjectType.MaterialStream And
                                                                                             o.ObjectType <> ObjectType.EnergyStream).ToList()
        Dim uosO = FlowsheetSurface.FindObjectsAtBounds(x + w, y - 250, 250, 500).Where(Function(o) o.ObjectType <> ObjectType.MaterialStream And
                                                                                             o.ObjectType <> ObjectType.EnergyStream).ToList()

        mstrs = mstrs.OrderBy(Function(o) Math.Abs(gobj.X - o.X) + Math.Abs(gobj.Y - o.Y)).ToList()
        mstrsI = mstrsI.OrderBy(Function(o) Math.Abs(gobj.X - o.X) + Math.Abs(gobj.Y - o.Y)).ToList()
        mstrsO = mstrsO.OrderBy(Function(o) Math.Abs(gobj.X - o.X) + Math.Abs(gobj.Y - o.Y)).ToList()
        estrs = estrs.OrderBy(Function(o) Math.Abs(gobj.X - o.X) + Math.Abs(gobj.Y - o.Y)).ToList()
        estrsI = estrsI.OrderBy(Function(o) Math.Abs(gobj.X - o.X) + Math.Abs(gobj.Y - o.Y)).ToList()
        estrsO = estrsO.OrderBy(Function(o) Math.Abs(gobj.X - o.X) + Math.Abs(gobj.Y - o.Y)).ToList()
        uosI = uosI.OrderBy(Function(o) Math.Abs(gobj.X - o.X) + Math.Abs(gobj.Y - o.Y)).ToList()
        uosO = uosO.OrderBy(Function(o) Math.Abs(gobj.X - o.X) + Math.Abs(gobj.Y - o.Y)).ToList()

        Select Case obj.GraphicObject.ObjectType
            Case ObjectType.MaterialStream
                If scheme = 2 And uosI.Count > 0 Then
                    Try : ConnectObject(uosI(0), gobj) : Catch : End Try
                End If
                If scheme = 2 And uosO.Count > 0 Then
                    Try : ConnectObject(gobj, uosO(0)) : Catch : End Try
                End If
            Case ObjectType.EnergyStream
                If scheme = 2 And uosI.Count > 0 Then
                    Try : ConnectObject(uosI(0), gobj) : Catch : End Try
                End If
                If scheme = 2 And uosO.Count > 0 Then
                    Try : ConnectObject(gobj, uosO(0)) : Catch : End Try
                End If
            Case ObjectType.AbsorptionColumn
                If scheme = 2 And mstrs.Count > 0 Then
                    For i = 0 To mstrs.Count
                        If i > 3 Then Exit For
                        If i < 2 Then
                            Try : ConnectObjects(mstrs(i), gobj, 0, i) : Catch : End Try
                        Else
                            Try : ConnectObjects(gobj, mstrs(i - 2), i - 2, 0) : Catch : End Try
                        End If
                    Next
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y + h - 40, ,,, False)
                    Dim m2 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y, ,,, False)
                    Dim m3 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y + h - 40, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(SimulationObjects(m1).GraphicObject, gobj, 0, 1) : Catch : DeleteObject(m1, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m2).GraphicObject, 0, 0) : Catch : DeleteObject(m2, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m3).GraphicObject, 1, 0) : Catch : DeleteObject(m3, False) : End Try
                End If
            Case ObjectType.Compressor
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then
                        Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                    End If
                    If mstrsO.Count > 0 Then
                        Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                    End If
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y,,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m1).GraphicObject, 0, 0) : Catch : DeleteObject(m1, False) : End Try
                End If
                If scheme = 2 And estrsI.Count > 0 Then
                    If estrsI.Count > 0 Then
                        Try : ConnectObjects(estrsI(0), gobj, 0, 0) : Catch : End Try
                    End If
                Else
                    Dim e1 = AddObjectToSurface(ObjectType.EnergyStream, x - 60, y + h + 60, ,,, False)
                    Try : ConnectObjects(SimulationObjects(e1).GraphicObject, gobj, 0, 1) : Catch : DeleteObject(e1, False) : End Try
                End If
            Case ObjectType.DistillationColumn
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                    If mstrsO.Count > 0 Then
                        Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                        Try : ConnectObjects(gobj, mstrsO(1), 1, 0) : Catch : End Try
                    End If
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y - 40, ,,, False)
                    Dim m2 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y + h + 40, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m1).GraphicObject, 0, 0) : Catch : DeleteObject(m1, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m2).GraphicObject, 1, 0) : Catch : DeleteObject(m2, False) : End Try
                End If
                If scheme = 2 And estrs.Count > 0 Then
                    If estrsI.Count > 0 Then Try : ConnectObjects(estrsI(0), gobj, 0, 10) : Catch : End Try
                    If estrsO.Count > 0 Then Try : ConnectObjects(gobj, estrsO(0), 10, 0) : Catch : End Try
                Else
                    Dim e1 = AddObjectToSurface(ObjectType.EnergyStream, x + w + 60, y + 40, ,,, False)
                    Dim e2 = AddObjectToSurface(ObjectType.EnergyStream, x + w + 60, y + h - 40, ,,, False)
                    Try : ConnectObjects(SimulationObjects(e2).GraphicObject, gobj, 0, 10) : Catch : DeleteObject(e1, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(e1).GraphicObject, 10, 0) : Catch : DeleteObject(e2, False) : End Try
                End If
            Case ObjectType.Expander, ObjectType.Cooler
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                    If mstrsO.Count > 0 Then Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m1).GraphicObject, 0, 0) : Catch : DeleteObject(m1, False) : End Try
                End If
                If scheme = 2 And estrs.Count > 0 Then
                    If estrsO.Count > 0 Then ConnectObjects(gobj, estrsO(0), 0, 0)
                Else
                    Dim e1 = AddObjectToSurface(ObjectType.EnergyStream, x + w + 60, y + h + 60, ,,, False)
                    Try : ConnectObjects(gobj, SimulationObjects(e1).GraphicObject, 0, 0) : Catch : DeleteObject(e1, False) : End Try
                End If
            Case ObjectType.Heater
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                    If mstrsO.Count > 0 Then Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m1).GraphicObject, 0, 0) : Catch : DeleteObject(m1, False) : End Try
                End If
                If scheme = 2 And estrs.Count > 0 Then
                    If estrsI.Count > 0 Then Try : ConnectObjects(estrsI(0), gobj, 0, 1) : Catch : End Try
                Else
                    Dim e1 = AddObjectToSurface(ObjectType.EnergyStream, x - 60, y + h + 60, ,,, False)
                    Try : ConnectObjects(SimulationObjects(e1).GraphicObject, gobj, 0, 1) : Catch : DeleteObject(e1, False) : End Try
                End If
            Case ObjectType.HeatExchanger
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then
                        Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                        Try : ConnectObjects(mstrsI(1), gobj, 0, 1) : Catch : End Try
                    End If
                    If mstrsO.Count > 0 Then
                        Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                        Try : ConnectObjects(gobj, mstrsO(1), 1, 0) : Catch : End Try
                    End If
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y - 40, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y + 40, ,,, False)
                    Dim m2 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y - 40, ,,, False)
                    Dim m3 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y + 40, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(SimulationObjects(m1).GraphicObject, gobj, 0, 1) : Catch : DeleteObject(m1, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m2).GraphicObject, 0, 0) : Catch : DeleteObject(m2, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m3).GraphicObject, 1, 0) : Catch : DeleteObject(m3, False) : End Try
                End If
            Case ObjectType.NodeIn
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then
                        Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                        Try : ConnectObjects(mstrsI(1), gobj, 0, 1) : Catch : End Try
                        Try : ConnectObjects(mstrsI(2), gobj, 0, 2) : Catch : End Try
                    End If
                    If mstrsO.Count > 0 Then
                        Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                    End If
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y + 40, ,,, False)
                    Dim m2 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y + 40, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(SimulationObjects(m1).GraphicObject, gobj, 0, 1) : Catch : DeleteObject(m1, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m2).GraphicObject, 0, 0) : Catch : DeleteObject(m2, False) : End Try
                End If
            Case ObjectType.NodeOut
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then
                        Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                    End If
                    If mstrsO.Count > 0 Then
                        Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                        Try : ConnectObjects(gobj, mstrsO(1), 1, 0) : Catch : End Try
                        Try : ConnectObjects(gobj, mstrsO(2), 2, 0) : Catch : End Try
                    End If
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y, ,,, False)
                    Dim m2 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y + 40, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m1).GraphicObject, 0, 0) : Catch : DeleteObject(m1, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m2).GraphicObject, 1, 0) : Catch : DeleteObject(m2, False) : End Try
                End If
            Case ObjectType.Pipe
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                    If mstrsO.Count > 0 Then Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m1).GraphicObject, 0, 0) : Catch : DeleteObject(m1, False) : End Try
                End If
                If scheme = 2 And estrs.Count > 0 Then
                    If estrsO.Count > 0 Then Try : ConnectObjects(gobj, estrsO(0), 0, 0) : Catch : End Try
                Else
                    Dim e1 = AddObjectToSurface(ObjectType.EnergyStream, x + w + 60, y + h + 60, ,,, False)
                    Try : ConnectObjects(gobj, SimulationObjects(e1).GraphicObject, 0, 0) : Catch : DeleteObject(e1, False) : End Try
                End If
            Case ObjectType.Pump
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                    If mstrsO.Count > 0 Then Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m1).GraphicObject, 0, 0) : Catch : DeleteObject(m1, False) : End Try
                End If
                If scheme = 2 And estrs.Count > 0 Then
                    If estrsI.Count > 0 Then Try : ConnectObjects(estrsI(0), gobj, 0, 1) : Catch : End Try
                Else
                    Dim e1 = AddObjectToSurface(ObjectType.EnergyStream, x - 60, y + h + 60, ,,, False)
                    Try : ConnectObjects(SimulationObjects(e1).GraphicObject, gobj, 0, 1) : Catch : DeleteObject(e1, False) : End Try
                End If
            Case ObjectType.RCT_Conversion
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                    If mstrsO.Count > 0 Then Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y - 40, ,,, False)
                    Dim m2 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y + h + 40, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m1).GraphicObject, 0, 0) : Catch : DeleteObject(m1, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m2).GraphicObject, 1, 0) : Catch : DeleteObject(m2, False) : End Try
                End If
                If scheme = 2 And estrs.Count > 0 Then
                    If estrsO.Count > 0 Then ConnectObjects(gobj, estrsO(0), 2, 0)
                Else
                    Dim e1 = AddObjectToSurface(ObjectType.EnergyStream, x + w + 60, y + h + 60, ,,, False)
                    Try : ConnectObjects(gobj, SimulationObjects(e1).GraphicObject, 2, 0) : Catch : DeleteObject(e1, False) : End Try
                End If
            Case ObjectType.RCT_CSTR, ObjectType.RCT_PFR, ObjectType.RCT_Polymerization
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                    If mstrsO.Count > 0 Then Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m1).GraphicObject, 0, 0) : Catch : DeleteObject(m1, False) : End Try
                End If
                If scheme = 2 And estrs.Count > 0 Then
                    If estrsI.Count > 0 Then Try : ConnectObjects(estrsI(0), gobj, 0, 1) : Catch : End Try
                Else
                    Dim e1 = AddObjectToSurface(ObjectType.EnergyStream, x - 60, y + h + 60, ,,, False)
                    Try : ConnectObjects(SimulationObjects(e1).GraphicObject, gobj, 0, 1) : Catch : DeleteObject(e1, False) : End Try
                End If
            Case ObjectType.RCT_Equilibrium, ObjectType.RCT_Gibbs
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                    If mstrsO.Count > 0 Then Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y - 40, ,,, False)
                    Dim m2 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y + h + 40, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m1).GraphicObject, 0, 0) : Catch : DeleteObject(m1, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m2).GraphicObject, 1, 0) : Catch : DeleteObject(m2, False) : End Try
                End If
                If scheme = 2 And estrs.Count > 0 Then
                    If estrsI.Count > 0 Then Try : ConnectObjects(estrsI(0), gobj, 0, 1) : Catch : End Try
                Else
                    Dim e1 = AddObjectToSurface(ObjectType.EnergyStream, x - 60, y + h + 60, ,,, False)
                    Try : ConnectObjects(SimulationObjects(e1).GraphicObject, gobj, 0, 1) : Catch : DeleteObject(e1, False) : End Try
                End If
            Case ObjectType.ComponentSeparator
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                    If mstrsO.Count > 0 Then Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y - 40, ,,, False)
                    Dim m2 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y + h + 40, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m1).GraphicObject, 0, 0) : Catch : DeleteObject(m1, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m2).GraphicObject, 1, 0) : Catch : DeleteObject(m2, False) : End Try
                End If
                If scheme = 2 And estrs.Count > 0 Then
                    If estrsO.Count > 0 Then Try : ConnectObjects(gobj, estrsO(0), 0, 0) : Catch : End Try
                Else
                    Dim e1 = AddObjectToSurface(ObjectType.EnergyStream, x + 60, y + h + 60, ,,, False)
                    Try : ConnectObjects(gobj, SimulationObjects(e1).GraphicObject, 0, 0) : Catch : DeleteObject(e1, False) : End Try
                End If
            Case ObjectType.ShortcutColumn
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                    If mstrsO.Count > 0 Then
                        Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                        Try : ConnectObjects(gobj, mstrsO(1), 1, 0) : Catch : End Try
                    End If
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y - 40, ,,, False)
                    Dim m2 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y + h + 40, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m1).GraphicObject, 0, 0) : Catch : DeleteObject(m1, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m2).GraphicObject, 1, 0) : Catch : DeleteObject(m2, False) : End Try
                End If
                If scheme = 2 And estrs.Count > 0 Then
                    If estrsI.Count > 0 Then Try : ConnectObjects(estrsI(0), gobj, 0, 1) : Catch : End Try
                    If estrsO.Count > 0 Then Try : ConnectObjects(gobj, estrsO(0), 0, 0) : Catch : End Try
                Else
                    Dim e1 = AddObjectToSurface(ObjectType.EnergyStream, x + w + 60, y + 40, ,,, False)
                    Dim e2 = AddObjectToSurface(ObjectType.EnergyStream, x + w + 60, y + h - 40, ,,, False)
                    Try : ConnectObjects(SimulationObjects(e2).GraphicObject, gobj, 0, 1) : Catch : DeleteObject(e1, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(e1).GraphicObject, 0, 0) : Catch : DeleteObject(e2, False) : End Try
                End If
            Case ObjectType.Tank, ObjectType.Valve, ObjectType.OrificePlate, ObjectType.OT_Recycle
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                    If mstrsO.Count > 0 Then Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m1).GraphicObject, 0, 0) : Catch : DeleteObject(m1, False) : End Try
                End If
            Case ObjectType.Vessel, ObjectType.SolidSeparator, ObjectType.Filter
                If scheme = 2 And mstrs.Count > 0 Then
                    If mstrsI.Count > 0 Then Try : ConnectObjects(mstrsI(0), gobj, 0, 0) : Catch : End Try
                    If mstrsO.Count > 0 Then
                        Try : ConnectObjects(gobj, mstrsO(0), 0, 0) : Catch : End Try
                        Try : ConnectObjects(gobj, mstrsO(1), 1, 0) : Catch : End Try
                    End If
                Else
                    Dim m0 = AddObjectToSurface(ObjectType.MaterialStream, x - 60, y, ,,, False)
                    Dim m1 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y - 40, ,,, False)
                    Dim m2 = AddObjectToSurface(ObjectType.MaterialStream, x + w + 60, y + h + 40, ,,, False)
                    Try : ConnectObjects(SimulationObjects(m0).GraphicObject, gobj, 0, 0) : Catch : DeleteObject(m0, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m1).GraphicObject, 0, 0) : Catch : DeleteObject(m1, False) : End Try
                    Try : ConnectObjects(gobj, SimulationObjects(m2).GraphicObject, 1, 0) : Catch : DeleteObject(m2, False) : End Try
                End If
        End Select

    End Sub

    Public Sub ConnectObject(ByRef gObjFrom As GraphicObject, ByRef gObjTo As GraphicObject, Optional ByVal fidx As Integer = -1, Optional ByVal tidx As Integer = -1)

        ConnectObjects(gObjFrom, gObjTo, fidx, tidx)

    End Sub

    Public Sub DeleteObject(ByVal tag As String, Optional ByVal confirmation As Boolean = True)

        Dim gobj As GraphicObject = GetFlowsheetGraphicObject(tag)

        If Not gobj Is Nothing Then
            FlowsheetSurface.SelectedObject = gobj
            DeleteSelectedObject(Me, New EventArgs(), gobj, confirmation)
        ElseIf GraphicObjects.ContainsKey(tag) Then
            gobj = GraphicObjects(tag)
            FlowsheetSurface.SelectedObject = gobj
            DeleteSelectedObject(Me, New EventArgs(), gobj, confirmation)
        End If

    End Sub

    Public Sub CheckTag(obj As IGraphicObject)

        While GetFlowsheetSimulationObject(obj.Tag) IsNot Nothing
            If Regex.IsMatch(obj.Tag, "\d") Then
                obj.Tag = Regex.Replace(obj.Tag, "\d+", Function(m) (Integer.Parse(m.Value) + 1).ToString(New String("0", m.Value.Length)))
            Else
                'a tag without digits gets a number, because incrementing its digits would leave it unchanged
                obj.Tag = obj.Tag & " 2"
            End If
        End While

    End Sub

    Public Sub LoadFromMXML(xdoc As XDocument)

        Parallel.ForEach(xdoc.Descendants, Sub(xel1)
                                               SharedClasses.Utility.UpdateElementForMobileXMLLoading_CrossPlatformUI(xel1)
                                           End Sub)

        LoadFromXML(xdoc)

    End Sub

    Public Sub LoadFromXML(xdoc As XDocument) Implements IFlowsheet.LoadFromXML

        RaiseEvent FlowsheetLoadingFromXML(Me, New EventArgs())

        Dim ci As CultureInfo = CultureInfo.InvariantCulture

        Dim excs As New Concurrent.ConcurrentBag(Of Exception)

        'check version

        Dim sver = New Version("1.0.0.0")

        If xdoc.Element("DWSIM_Simulation_Data").Element("GeneralInfo")?.Element("BuildVersion") IsNot Nothing Then
            sver = New Version(xdoc.Element("DWSIM_Simulation_Data").Element("GeneralInfo").Element("BuildVersion").Value)
        End If

        If sver < New Version("5.0.0.0") Then
            For Each xel1 In xdoc.Descendants
                Utility.UpdateElement(xel1)
            Next
        End If

        'check saved from Classic UI

        Dim savedfromclui As Boolean = True

        If xdoc.Element("DWSIM_Simulation_Data").Element("GeneralInfo")?.Element("SavedFromClassicUI") IsNot Nothing Then
            savedfromclui = Boolean.Parse(xdoc.Element("DWSIM_Simulation_Data").Element("GeneralInfo").Element("SavedFromClassicUI").Value)
        End If

        If savedfromclui Then
            Try
                For Each xel1 In xdoc.Descendants
                    Utility.UpdateElementForNewUI(xel1)
                Next
            Catch ex As Exception
            End Try
        End If

        Dim data As List(Of XElement) = xdoc.Element("DWSIM_Simulation_Data").Element("Settings").Elements.ToList

        Try

            Options.LoadData(data)

            FlowsheetSurface.DrawFloatingTable = Options.DisplayFloatingPropertyTables
            FlowsheetSurface.DrawPropertyList = Options.DisplayCornerPropertyList

            If Not AvailableSystemsOfUnits.Contains(Options.SelectedUnitSystem1) Then
                AvailableSystemsOfUnits.Add(Options.SelectedUnitSystem1)
            End If

            'Files older than 6.3 predate the option and keep the behaviour they were saved with.
            'A file whose settings carry the option keeps its own value whatever its version says:
            'a headless save used to write no build version at all.
            If sver < New Version("6.3.0.0") AndAlso
                Not data.Any(Function(x) x.Name = "SkipEquilibriumCalculationOnDefinedStreams") Then
                Options.SkipEquilibriumCalculationOnDefinedStreams = False
            End If

        Catch ex As Exception
            excs.Add(New Exception(L10n.T("Error Loading Flowsheet Settings"), ex))
        End Try

        If xdoc.Element("DWSIM_Simulation_Data").Element("DynamicProperties") IsNot Nothing Then

            data = xdoc.Element("DWSIM_Simulation_Data").Element("DynamicProperties").Elements.ToList

            Try

                ExtraProperties = New ExpandoObject

                If Not data Is Nothing Then
                    For Each xel As XElement In data
                        Try
                            Dim propname = xel.Element("Name").Value
                            Dim proptype = xel.Element("PropertyType").Value
                            Dim assembly1 As Assembly = Nothing
                            For Each assembly In AppDomain.CurrentDomain.GetAssemblies()
                                If proptype.Contains(assembly.GetName().Name) Then
                                    assembly1 = assembly
                                    Exit For
                                End If
                            Next
                            If assembly1 IsNot Nothing Then
                                Dim ptype As Type = assembly1.GetType(proptype)
                                Dim propval = Newtonsoft.Json.JsonConvert.DeserializeObject(xel.Element("Data").Value, ptype)
                                DirectCast(ExtraProperties, IDictionary(Of String, Object))(propname) = propval
                            ElseIf proptype = "System.String" Then
                                ' the runtime may keep System.String in an assembly whose name is not part of the type name
                                DirectCast(ExtraProperties, IDictionary(Of String, Object))(propname) = Newtonsoft.Json.JsonConvert.DeserializeObject(Of String)(xel.Element("Data").Value)
                            End If
                        Catch ex As Exception
                        End Try
                    Next
                End If

            Catch ex As Exception

                excs.Add(New Exception(L10n.T("Error Loading Dynamic Properties"), ex))

            End Try

        End If

        data = xdoc.Element("DWSIM_Simulation_Data").Element("GraphicObjects").Elements.ToList

        AddGraphicObjects(data, excs)

        data = xdoc.Element("DWSIM_Simulation_Data").Element("Compounds").Elements.ToList

        For Each xel As XElement In data
            Dim obj As New ConstantProperties
            obj.Name = xel.Element("Name").Value
            If Not AvailableCompounds.ContainsKey(obj.Name) Then AvailableCompounds.Add(obj.Name, obj)
            Options.SelectedComponents.Add(obj.Name, obj)
        Next

        Try
            For Each xel In data
                Options.SelectedComponents(xel.Element("Name").Value).LoadData(xel.Elements.ToList)
            Next
        Catch ex As Exception
            excs.Add(New Exception(L10n.T("Error Loading Compound Information"), ex))
        End Try

        data = xdoc.Element("DWSIM_Simulation_Data").Element("PropertyPackages").Elements.ToList

        For Each xel As XElement In data
            Try
                xel.Element("Type").Value = xel.Element("Type").Value.Replace("PortableDTL.DTL.SimulationObjects", "DWSIM.Thermodynamics")
                xel.Element("Type").Value = xel.Element("Type").Value.Replace("DWSIM.DWSIM.SimulationObjects", "DWSIM.Thermodynamics")
                Dim obj As PropertyPackage = Nothing
                If xel.Element("Type").Value.Contains("ThermoC") Then
                    Dim thermockey As String = "ThermoC Bridge"
                    If AvailablePropertyPackages.ContainsKey(thermockey) Then
                        obj = AvailablePropertyPackages(thermockey).ReturnInstance(xel.Element("Type").Value)
                    Else
                        Throw New Exception(L10n.T("The ThermoC bridge library was not found. Please download and install it in order to run this simulation."))
                    End If
                Else
                    Dim ppkey As String = xel.Element("ComponentName").Value
                    If ppkey = "" Then
                        obj = CType(New RaoultPropertyPackage().ReturnInstance(xel.Element("Type").Value), PropertyPackage)
                    Else
                        Dim ptype = xel.Element("Type").Value
                        If ppkey.Contains("1978") And ptype.Contains("PengRobinsonPropertyPackage") Then
                            ptype = ptype.Replace("PengRobinson", "PengRobinson1978")
                        End If
                        If ppkey.Contains("Seawater") Then ppkey = "Seawater IAPWS-08"
                        If AvailablePropertyPackages.ContainsKey(ppkey) Then
                            obj = AvailablePropertyPackages(ppkey).ReturnInstance(ptype)
                        Else
                            Throw New Exception(L10n.T("The {0} Property Package library was not found. Please download and install it in order to run this simulation.", ppkey))
                        End If
                    End If
                End If
                obj.LoadData(xel.Elements.ToList)
                Dim newID As String = Guid.NewGuid.ToString
                If Options.PropertyPackages.ContainsKey(obj.UniqueID) Then obj.UniqueID = newID
                obj.Flowsheet = Me
                Options.PropertyPackages.Add(obj.UniqueID, obj)
            Catch ex As Exception
                excs.Add(New Exception(L10n.T("Error Loading Property Package Information"), ex))
            End Try
        Next

        data = xdoc.Element("DWSIM_Simulation_Data").Element("SimulationObjects").Elements.ToList

        Dim objlist As New Concurrent.ConcurrentBag(Of ISimulationObject)

        For Each xel In data
            Try
                Dim id As String = xel.<Name>.Value
                Dim obj As ISimulationObject = Nothing
                If xel.Element("Type").Value.Contains("Streams.MaterialStream") Then
                    obj = New MaterialStream()
                Else
                    Dim uokey As String = xel.Element("ComponentDescription").Value
                    If ExternalUnitOperations.ContainsKey(uokey) Then
                        obj = ExternalUnitOperations(uokey).ReturnInstance(xel.Element("Type").Value)
                    Else
                        obj = UnitOperations.Resolver.ReturnInstance(xel.Element("Type").Value)
                    End If
                End If
                Dim gobj As IGraphicObject = (From go As IGraphicObject In
                                    FlowsheetSurface.DrawingObjects Where go.Name = id).SingleOrDefault
                obj.GraphicObject = gobj
                gobj.Owner = obj
                obj.SetFlowsheet(Me)
                If Not gobj Is Nothing Then
                    DirectCast(obj, ICustomXMLSerialization).LoadData(xel.Elements.ToList)
                    If TypeOf obj Is Streams.MaterialStream Then
                        For Each phase As BaseClasses.Phase In DirectCast(obj, Streams.MaterialStream).Phases.Values
                            For Each c As ConstantProperties In Options.SelectedComponents.Values
                                phase.Compounds(c.Name).ConstantProperties = c
                            Next
                        Next
                    ElseIf TypeOf obj Is CapeOpenUO Then
                        If DirectCast(obj, CapeOpenUO)._seluo.Name.ToLower.Contains("chemsep") Then
                            DirectCast(gobj, CAPEOPENGraphic).ChemSep = True
                            If gobj.Height = 40 And gobj.Width = 40 Then
                                gobj.Width = 144
                                gobj.Height = 180
                            End If
                        End If
                    ElseIf TypeOf obj Is Input Then
                        GraphicObjectControlPanelModeEditors.SetInputDelegate(gobj, obj)
                    ElseIf TypeOf obj Is PIDController Then
                        GraphicObjectControlPanelModeEditors.SetPIDDelegate(gobj, obj)
                    End If
                End If
                objlist.Add(obj)
            Catch ex As Exception
                excs.Add(New Exception(L10n.T("Error Loading Unit Operation Information"), ex))
            End Try
        Next

        AddSimulationObjects(objlist, excs)

        data = xdoc.Element("DWSIM_Simulation_Data").Element("GraphicObjects").Elements.ToList

        AddTables(data, excs)

        data = xdoc.Element("DWSIM_Simulation_Data").Element("ReactionSets").Elements.ToList

        Options.ReactionSets.Clear()

        For Each xel As XElement In data
            Try
                Dim obj As New ReactionSet()
                obj.LoadData(xel.Elements.ToList)
                Options.ReactionSets.Add(obj.ID, obj)
            Catch ex As Exception
                excs.Add(New Exception(L10n.T("Error Loading Reaction Set Information"), ex))
            End Try
        Next

        data = xdoc.Element("DWSIM_Simulation_Data").Element("Reactions").Elements.ToList

        For Each xel As XElement In data
            Try
                Dim obj As New Reaction()
                obj.LoadData(xel.Elements.ToList)
                Options.Reactions.Add(obj.ID, obj)
            Catch ex As Exception
                excs.Add(New Exception(L10n.T("Error Loading Reaction Information"), ex))
            End Try
        Next

        If xdoc.Element("DWSIM_Simulation_Data").Element("StoredSolutions") IsNot Nothing Then

            data = xdoc.Element("DWSIM_Simulation_Data").Element("StoredSolutions").Elements.ToList

            StoredSolutions.Clear()

            For Each xel As XElement In data
                Try
                    StoredSolutions.Add(xel.@ID, xel.Elements.ToList())
                Catch ex As Exception
                End Try
            Next

        End If

        If xdoc.Element("DWSIM_Simulation_Data").Element("DynamicsManager") IsNot Nothing Then

            data = xdoc.Element("DWSIM_Simulation_Data").Element("DynamicsManager").Elements.ToList

            Try
                DirectCast(DynamicsManager, ICustomXMLSerialization).LoadData(data)
            Catch ex As Exception
                excs.Add(New Exception(L10n.T("Error Loading Dynamics Manager Information"), ex))
            End Try

        End If

        If xdoc.Element("DWSIM_Simulation_Data").Element("OptimizationCases") IsNot Nothing Then

            data = xdoc.Element("DWSIM_Simulation_Data").Element("OptimizationCases").Elements.ToList

            For Each xel As XElement In data
                Try
                    Dim obj As New Optimization.OptimizationCase
                    obj.LoadData(xel.Elements.ToList)
                    OptimizationCollection.Add(obj)
                Catch ex As Exception
                    excs.Add(New Exception(L10n.T("Error Loading Optimization Case Information"), ex))
                End Try
            Next

        End If

        If xdoc.Element("DWSIM_Simulation_Data").Element("SensitivityAnalysis") IsNot Nothing Then

            data = xdoc.Element("DWSIM_Simulation_Data").Element("SensitivityAnalysis").Elements.ToList

            For Each xel As XElement In data
                Try
                    Dim obj As New Optimization.SensitivityAnalysisCase
                    obj.LoadData(xel.Elements.ToList)
                    SensAnalysisCollection.Add(obj)
                Catch ex As Exception
                    excs.Add(New Exception(L10n.T("Error Loading Sensitivity Analysis Case Information"), ex))
                End Try
            Next

        End If

        If xdoc.Element("DWSIM_Simulation_Data").Element("PetroleumAssays") IsNot Nothing Then

            If FlowsheetOptions.PetroleumAssays Is Nothing Then
                FlowsheetOptions.PetroleumAssays = New Dictionary(Of String, SharedClasses.Utilities.PetroleumCharacterization.Assay.Assay)
            End If
            FlowsheetOptions.PetroleumAssays.Clear()

            data = xdoc.Element("DWSIM_Simulation_Data").Element("PetroleumAssays").Elements.ToList

            For Each xel As XElement In data
                Try
                    Dim obj As New SharedClasses.Utilities.PetroleumCharacterization.Assay.Assay()
                    obj.LoadData(xel.Elements.ToList)
                    If Not FlowsheetOptions.PetroleumAssays.ContainsKey(obj.Name) Then
                        FlowsheetOptions.PetroleumAssays.Add(obj.Name, obj)
                    End If
                Catch ex As Exception
                    excs.Add(New Exception(L10n.T("Error Loading Petroleum Assay Information"), ex))
                End Try
            Next

        End If

        Scripts = New Dictionary(Of String, Interfaces.IScript)

        If xdoc.Element("DWSIM_Simulation_Data").Element("ScriptItems") IsNot Nothing Then

            data = xdoc.Element("DWSIM_Simulation_Data").Element("ScriptItems").Elements.ToList

            Dim i As Integer = 0
            For Each xel As XElement In data
                Try
                    Dim obj As New Script()
                    obj.LoadData(xel.Elements.ToList)
                    Scripts.Add(obj.ID, obj)
                Catch ex As Exception
                    excs.Add(New Exception(L10n.T("Error Loading Script Item Information"), ex))
                End Try
                i += 1
            Next

        End If

        Charts = New Dictionary(Of String, Interfaces.IChart)

        If xdoc.Element("DWSIM_Simulation_Data").Element("ChartItems") IsNot Nothing Then

            data = xdoc.Element("DWSIM_Simulation_Data").Element("ChartItems").Elements.ToList

            Dim i As Integer = 0
            For Each xel As XElement In data
                Try
                    Dim obj As New SharedClasses.Charts.Chart()
                    obj.LoadData(xel.Elements.ToList)
                    Charts.Add(obj.ID, obj)
                Catch ex As Exception
                    excs.Add(New Exception(L10n.T("Error Loading Chart Item Information"), ex))
                End Try
                i += 1
            Next

        End If

        ParticleSizeDistributions = New List(Of ISolidParticleSizeDistribution)

        If xdoc.Element("DWSIM_Simulation_Data").Element("ParticleSizeDistributions") IsNot Nothing Then

            data = xdoc.Element("DWSIM_Simulation_Data").Element("ParticleSizeDistributions").Elements.ToList

            Dim i As Integer = 0
            For Each xel As XElement In data
                Try
                    Dim obj As New SharedClassesCSharp.Solids.SolidParticleSizeDistribution()
                    obj.LoadData(xel.Elements.ToList)
                    ParticleSizeDistributions.Add(obj)
                Catch ex As Exception
                    excs.Add(New Exception(L10n.T("Error Loading PSD Item Information"), ex))
                End Try
                i += 1
            Next

        End If

        Results = New SharedClasses.DWSIM.Flowsheet.FlowsheetResults

        If xdoc.Element("DWSIM_Simulation_Data").Element("Results") IsNot Nothing Then

            data = xdoc.Element("DWSIM_Simulation_Data").Element("Results").Elements.ToList

            DirectCast(Results, ICustomXMLSerialization).LoadData(data)

        End If

        GHGEmissionCompositions = New Dictionary(Of String, IGHGComposition)()

        If LoadSpreadsheetData IsNot Nothing Then LoadSpreadsheetData.Invoke(xdoc)

        If LoadLayoutData IsNot Nothing Then LoadLayoutData.Invoke(xdoc)

        ProcessScripts(Enums.Scripts.EventType.SimulationOpened, Enums.Scripts.ObjectType.Simulation, "")

        RaiseEvent FlowsheetLoadedFromXML(Me, New EventArgs())

        If excs.Count > 0 Then
            If Settings.AutomationMode Then
                'throw errors
                Throw New AggregateException(excs)
            Else
                ShowMessage(L10n.T("Some errors where found while parsing the XML file. The simulation might not work as expected. Please read the subsequent messages for more details."), IFlowsheet.MessageType.GeneralError)
                For Each ex As Exception In excs
                    ShowMessage(ex.Message.ToString & ": " & ex.InnerException.ToString, IFlowsheet.MessageType.GeneralError)
                Next
            End If
        Else
            ShowMessage(L10n.T("Data loaded successfully."), IFlowsheet.MessageType.Information)
        End If

    End Sub

    Public Function SaveToMXML() As XDocument

        Dim xdoc = SaveToXML()

        Parallel.ForEach(xdoc.Descendants, Sub(xel1)
                                               Try
                                                   SharedClasses.Utility.UpdateElementForMobileXMLSaving_CrossPlatformUI(xel1)
                                               Catch ex As Exception
                                               End Try
                                           End Sub)

        Return xdoc

    End Function

    Public Function SaveToXML() As XDocument Implements IFlowsheet.SaveToXML

        RaiseEvent FlowsheetSavingToXML(Me, New EventArgs())

        Dim xdoc As New XDocument()
        Dim xel As XElement

        Dim ci As CultureInfo = CultureInfo.InvariantCulture

        xdoc.Add(New XElement("DWSIM_Simulation_Data"))
        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("GeneralInfo"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("GeneralInfo")

        'The loader reads the build version to decide which defaults a file predates, so a
        'headless save writes it too; without an entry assembly, or with one older than the engine
        '(an automation program of its own at 1.0.0.0, read back as a file from before 5.0), it is
        'this assembly's version.
        Dim engineVersion = GetType(FlowsheetBase).Assembly.GetName().Version
        Dim appver = Assembly.GetEntryAssembly()?.GetName().Version
        If appver Is Nothing OrElse appver < engineVersion Then appver = engineVersion
        xel.Add(New XElement("BuildVersion", appver.ToString))
        If Not DWSIM.GlobalSettings.Settings.AutomationMode Then
            xel.Add(New XElement("BuildDate", CType("01/01/2000", DateTime).AddDays(appver.Build).AddSeconds(appver.Revision * 2)))
            If GlobalSettings.Settings.RunningPlatform() = GlobalSettings.Settings.Platform.Mac Then
                xel.Add(New XElement("OSInfo", "macOS " + Environment.OSVersion.ToString()))
            Else
                xel.Add(New XElement("OSInfo", Environment.OSVersion.Platform.ToString() & ", Version " & Environment.OSVersion.Version.ToString()))
            End If
        End If
        xel.Add(New XElement("SavedOn", Date.Now))
        xel.Add(New XElement("SavedFromClassicUI", False))

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("SimulationObjects"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("SimulationObjects")

        For Each so As ICustomXMLSerialization In SimulationObjects.Values
            DirectCast(so, ISimulationObject).SetFlowsheet(Me)
            xel.Add(New XElement("SimulationObject", {so.SaveData().ToArray()}))
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("Settings"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("Settings")
        xel.Add(Options.SaveData().ToArray())

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("DynamicProperties"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("DynamicProperties")

        Dim extraprops = DirectCast(ExtraProperties, IDictionary(Of String, Object))
        For Each item In extraprops
            Try
                xel.Add(New XElement("Property", {New XElement("Name", item.Key),
                                                                       New XElement("PropertyType", item.Value.GetType.ToString),
                                                                       New XElement("Data", Newtonsoft.Json.JsonConvert.SerializeObject(item.Value))}))
            Catch ex As Exception
            End Try
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("GraphicObjects"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("GraphicObjects")

        For Each go As GraphicObject In FlowsheetSurface.DrawingObjects
            If Not go.IsConnector Then xel.Add(New XElement("GraphicObject", go.SaveData().ToArray()))
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("PropertyPackages"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("PropertyPackages")

        For Each pp As KeyValuePair(Of String, IPropertyPackage) In Options.PropertyPackages
            Dim createdms As Boolean = False
            If pp.Value.CurrentMaterialStream Is Nothing Then
                Dim ms As New Streams.MaterialStream("", "")
                AddCompoundsToMaterialStream(ms)
                pp.Value.CurrentMaterialStream = ms
                createdms = True
            End If
            xel.Add(New XElement("PropertyPackage", {New XElement("ID", pp.Key), DirectCast(pp.Value, ICustomXMLSerialization).SaveData().ToArray()}))
            If createdms Then pp.Value.CurrentMaterialStream = Nothing
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("Compounds"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("Compounds")

        For Each cp As ConstantProperties In Options.SelectedComponents.Values
            xel.Add(New XElement("Compound", cp.SaveData().ToArray()))
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("ReactionSets"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("ReactionSets")

        For Each pp As KeyValuePair(Of String, IReactionSet) In Options.ReactionSets
            xel.Add(New XElement("ReactionSet", DirectCast(pp.Value, ICustomXMLSerialization).SaveData().ToArray()))
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("Reactions"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("Reactions")

        For Each pp As KeyValuePair(Of String, IReaction) In Options.Reactions
            xel.Add(New XElement("Reaction", {DirectCast(pp.Value, ICustomXMLSerialization).SaveData().ToArray()}))
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("StoredSolutions"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("StoredSolutions")

        For Each pp As KeyValuePair(Of String, List(Of XElement)) In StoredSolutions
            xel.Add(New XElement("Solution", New XAttribute("ID", pp.Key), pp.Value))
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("DynamicsManager"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("DynamicsManager")

        xel.Add(DirectCast(DynamicsManager, ICustomXMLSerialization).SaveData().ToArray())

        Dim flsconfig As New System.Text.StringBuilder()

        If Not GlobalSettings.Settings.AutomationMode Then

            With flsconfig
                .Append(FlowsheetSurface.Zoom.ToString(ci) & ";")
                .Append("0;")
                .Append("0")
            End With

            xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("FlowsheetView"))
            xel = xdoc.Element("DWSIM_Simulation_Data").Element("FlowsheetView")

            xel.Add(flsconfig.ToString)

        End If

        xel = xdoc.Element("DWSIM_Simulation_Data")

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("OptimizationCases"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("OptimizationCases")

        For Each pp As Optimization.OptimizationCase In OptimizationCollection
            xel.Add(New XElement("OptimizationCase", {pp.SaveData().ToArray()}))
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("SensitivityAnalysis"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("SensitivityAnalysis")

        For Each pp As Optimization.SensitivityAnalysisCase In SensAnalysisCollection
            xel.Add(New XElement("SensitivityAnalysisCase", {pp.SaveData().ToArray()}))
        Next

        ' The petroleum assays of the simulation. They were written by the Windows interface and by
        ' nothing else, so a crude characterized in the cross-platform one lost its assay, and with it
        ' the curve, the contaminants and the light ends, on the first save.
        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("PetroleumAssays"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("PetroleumAssays")

        If FlowsheetOptions.PetroleumAssays Is Nothing Then
            FlowsheetOptions.PetroleumAssays = New Dictionary(Of String, SharedClasses.Utilities.PetroleumCharacterization.Assay.Assay)
        End If

        For Each pa In FlowsheetOptions.PetroleumAssays
            xel.Add(New XElement("Assay", pa.Value.SaveData().ToArray()))
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("ScriptItems"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("ScriptItems")

        For Each scr As Script In Scripts.Values
            xel.Add(New XElement("ScriptItem", scr.SaveData().ToArray()))
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("ChartItems"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("ChartItems")

        For Each ch As SharedClasses.Charts.Chart In Charts.Values
            xel.Add(New XElement("ChartItem", ch.SaveData().ToArray()))
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("ParticleSizeDistributions"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("ParticleSizeDistributions")

        For Each psd In ParticleSizeDistributions
            xel.Add(New XElement("ParticleSizeDistribution", DirectCast(psd, ICustomXMLSerialization).SaveData().ToArray()))
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("Results"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("Results")
        xel.Add(DirectCast(Results, ICustomXMLSerialization).SaveData().ToArray())

        If SaveSpreadsheetData IsNot Nothing Then SaveSpreadsheetData.Invoke(xdoc)

        If SaveLayoutData IsNot Nothing Then SaveLayoutData.Invoke(xdoc)

        RaiseEvent FlowsheetSavedToXML(Me, New EventArgs())

        Return xdoc

    End Function

    Public Sub RequestSave() Implements IFlowsheet.RequestSave

        Throw New NotImplementedException()

    End Sub

    Public Sub RequestSaveWithDirectory(directory As String) Implements IFlowsheet.RequestSaveWithDirectory

        Throw New NotImplementedException()

    End Sub

    Public Sub RequestSaveWithPath(filepath As String) Implements IFlowsheet.RequestSaveWithPath

        Throw New NotImplementedException()

    End Sub

    Public Function GetProcessData() As List(Of XElement) Implements IFlowsheet.GetProcessData

        Dim dlist As New List(Of XElement)

        For Each so As SharedClasses.UnitOperations.BaseClass In SimulationObjects.Values
            so.SetFlowsheet(Me)
            dlist.Add(New XElement("SimulationObject", {so.SaveData().ToArray()}))
        Next

        Return dlist

    End Function

    Public Sub LoadProcessData(data As List(Of XElement)) Implements IFlowsheet.LoadProcessData

        For Each xel In data
            Dim id As String = xel.<Name>.Value
            Dim obj = SimulationObjects(id)
            obj.LoadData(xel.Elements.ToList)
            If TypeOf obj Is Streams.MaterialStream Then
                Dim stream = DirectCast(obj, Streams.MaterialStream)
                For Each p In stream.Phases.Values
                    For Each c In p.Compounds.Values
                        c.ConstantProperties = SelectedCompounds(c.Name)
                    Next
                Next
            End If
        Next

    End Sub

    Sub AddGraphicObjects(data As List(Of XElement), excs As Concurrent.ConcurrentBag(Of Exception),
                      Optional ByVal pkey As String = "", Optional ByVal shift As Integer = 0, Optional ByVal reconnectinlets As Boolean = False)

        Dim objcount As Integer

        For Each xel As XElement In data
            Try
                ' An empty <GraphicObject/> carries nothing to read. Files written by older versions contain
                ' one - the FOSSEE flowsheets do - and dereferencing its missing children failed the load of
                ' the whole flowsheet: four NullReferenceExceptions, none of them about a real object.
                If xel.Element("Type") Is Nothing OrElse xel.Element("ObjectType") Is Nothing Then Continue For
                xel.Element("Type").Value = xel.Element("Type").Value.Replace("Microsoft.MSDN.Samples.GraphicObjects", "DWSIM.DrawingTools.GraphicObjects")
                xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("OT_Ajuste", "OT_Adjust")
                xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("OT_Especificacao", "OT_Spec")
                xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("OT_Reciclo", "OT_Recycle")
                xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("GO_Texto", "GO_Text")
                xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("GO_Figura", "GO_Image")
                Dim obj As GraphicObject = Nothing
                Dim t As Type = Type.GetType(xel.Element("Type").Value, False)
                If Not t Is Nothing Then obj = CType(Activator.CreateInstance(t), GraphicObject)
                If obj Is Nothing Then
                    If xel.Element("Type").Value.Contains("OxyPlotGraphic") Then
                        obj = CType(Extended.Shared.ReturnInstance(xel.Element("Type").Value.Replace("Shapes", "Charts")), GraphicObject)
                    Else
                        obj = CType(GraphicObject.ReturnInstance(xel.Element("Type").Value), GraphicObject)
                    End If
                End If
                If Not obj Is Nothing Then
                    obj.LoadData(xel.Elements.ToList)
                    obj.Name = pkey & obj.Name
                    obj.X += shift
                    obj.Y += shift
                    If pkey <> "" Then
                        ' a pasted copy starts free to move
                        obj.PositionLocked = False
                        objcount = (From go As IGraphicObject In FlowsheetSurface.DrawingObjects Select go Where go.Tag.Equals(obj.Tag)).Count
                        If objcount > 0 Then obj.Tag += "_copy"
                    End If
                    If TypeOf obj Is TableGraphic Then
                        DirectCast(obj, TableGraphic).Flowsheet = Me
                    ElseIf TypeOf obj Is MasterTableGraphic Then
                        DirectCast(obj, MasterTableGraphic).Flowsheet = Me
                    ElseIf TypeOf obj Is SpreadsheetTableGraphic Then
                        DirectCast(obj, SpreadsheetTableGraphic).Flowsheet = Me
                    ElseIf TypeOf obj Is Charts.OxyPlotGraphic Then
                        DirectCast(obj, Charts.OxyPlotGraphic).Flowsheet = Me
                    ElseIf TypeOf obj Is RigorousColumnGraphic Or TypeOf obj Is AbsorptionColumnGraphic Or TypeOf obj Is CAPEOPENGraphic Then
                        obj.CreateConnectors(xel.Element("InputConnectors").Elements.Count, xel.Element("OutputConnectors").Elements.Count)
                        obj.PositionConnectors()
                    ElseIf TypeOf obj Is ExternalUnitOperationGraphic Then
                        Dim euo = SharedClasses.Utility.FindExternalUnitOperation(ExternalUnitOperations.Values, obj.Description)
                        If euo IsNot Nothing Then
                            obj.Owner = euo
                            DirectCast(euo, Interfaces.ISimulationObject).GraphicObject = obj
                            obj.CreateConnectors(0, 0)
                            obj.Owner = Nothing
                            DirectCast(euo, Interfaces.ISimulationObject).GraphicObject = Nothing
                            'The palette instance builds the ports of its default configuration; a unit with more
                            'feeds or products than that needs room for every saved port before the connections
                            'below are restored. The unit trims the spare ones the next time it builds its ports.
                            ExternalUnitOperationGraphic.PadSavedConnectors(obj, xel)
                        Else
                            Try
                                obj.CreateConnectors(0, 0)
                            Catch ex As Exception
                            End Try
                        End If
                    Else
                        If obj.Name = "" Then obj.Name = obj.Tag
                        obj.CreateConnectors(0, 0)
                    End If
                    obj.Flowsheet = Me
                    If Not TypeOf obj Is TableGraphic Then
                        FlowsheetSurface.DrawingObjects.Add(obj)
                        GraphicObjects.Add(obj.Name, obj)
                    End If
                End If
            Catch ex As Exception
                excs.Add(New Exception(L10n.T("Error Loading Flowsheet Graphic Objects"), ex))
            End Try
        Next


        ' the inlet ports carry "objID|index" in ConnectorName while the outlets reconnect; their names come back afterwards
        Dim portNames As New Dictionary(Of Global.DWSIM.Interfaces.IConnectionPoint, String)
        For Each xel As XElement In data
            Try
                If xel.Element("Name") Is Nothing Then Continue For      ' the same empty element
                Dim id As String = pkey & xel.Element("Name").Value
                If id <> "" Then
                    Dim obj As IGraphicObject = (From go As IGraphicObject In FlowsheetSurface.DrawingObjects Where go.Name = id).SingleOrDefault
                    If obj Is Nothing Then obj = (From go As IGraphicObject In FlowsheetSurface.DrawingObjects Where go.Name = xel.Element("Name").Value).SingleOrDefault
                    If Not obj Is Nothing Then
                        If xel.Element("InputConnectors") IsNot Nothing Then
                            Dim i As Integer = 0
                            For Each xel2 As XElement In xel.Element("InputConnectors").Elements
                                If CBool(xel2.@IsAttached) = True Then
                                    If Not portNames.ContainsKey(obj.InputConnectors(i)) Then portNames(obj.InputConnectors(i)) = obj.InputConnectors(i).ConnectorName
                                    obj.InputConnectors(i).ConnectorName = pkey & xel2.@AttachedFromObjID & "|" & xel2.@AttachedFromConnIndex
                                    obj.InputConnectors(i).Type = CType([Enum].Parse(obj.InputConnectors(i).Type.GetType, xel2.@ConnType), ConType)
                                    If reconnectinlets Then
                                        Dim objFrom As IGraphicObject = (From go As IGraphicObject In FlowsheetSurface.DrawingObjects Where go.Name = xel2.@AttachedFromObjID).SingleOrDefault
                                        If Not objFrom Is Nothing Then
                                            If Not objFrom.OutputConnectors(CInt(xel2.@AttachedFromConnIndex)).IsAttached Then
                                                FlowsheetSurface.ConnectObject(CType(objFrom, GraphicObject), CType(obj, GraphicObject), CInt(xel2.@AttachedFromConnIndex), CInt(xel2.@AttachedToConnIndex))
                                            End If
                                        End If
                                    End If
                                End If
                                i += 1
                            Next
                        End If
                    End If
                End If
            Catch ex As Exception
                excs.Add(New Exception(L10n.T("Error Loading Flowsheet Object Connection Information"), ex))
            End Try
        Next

        For Each xel As XElement In data
            Try
                If xel.Element("Name") Is Nothing Then Continue For      ' the same empty element
                Dim id As String = pkey & xel.Element("Name").Value
                If id <> "" Then
                    Dim obj As IGraphicObject = (From go As IGraphicObject In FlowsheetSurface.DrawingObjects Where go.Name = id).SingleOrDefault
                    If Not obj Is Nothing Then
                        If xel.Element("OutputConnectors") IsNot Nothing Then
                            For Each xel2 As XElement In xel.Element("OutputConnectors").Elements
                                If CBool(xel2.@IsAttached) = True Then
                                    Dim objToID = pkey & xel2.@AttachedToObjID
                                    If objToID <> "" Then
                                        Dim objTo As IGraphicObject = (From go As IGraphicObject In FlowsheetSurface.DrawingObjects Where go.Name = objToID).SingleOrDefault
                                        If objTo Is Nothing Then objTo = (From go As IGraphicObject In FlowsheetSurface.DrawingObjects Where go.Name = xel2.@AttachedToObjID).SingleOrDefault
                                        Dim fromidx As Integer = -1
                                        Dim cp As IConnectionPoint = (From cp2 As IConnectionPoint In objTo.InputConnectors Select cp2 Where cp2.ConnectorName.Split("|"c)(0) = obj.Name).SingleOrDefault
                                        If cp Is Nothing Then cp = (From cp2 As IConnectionPoint In objTo.InputConnectors Select cp2 Where cp2.ConnectorName.Split("|"c)(0) = xel2.@AttachedToObjID).SingleOrDefault
                                        If Not cp Is Nothing Then
                                            fromidx = CInt(cp.ConnectorName.Split("|"c)(1))
                                        End If
                                        If Not obj Is Nothing And Not objTo Is Nothing Then FlowsheetSurface.ConnectObject(CType(obj, GraphicObject), CType(objTo, GraphicObject), fromidx, CInt(xel2.@AttachedToConnIndex))
                                    End If
                                End If
                            Next
                        End If
                        If xel.Element("EnergyConnector") IsNot Nothing Then
                            For Each xel2 As XElement In xel.Element("EnergyConnector").Elements
                                If CBool(xel2.@IsAttached) = True Then
                                    Dim objToID = pkey & xel2.@AttachedToObjID
                                    If objToID <> "" Then
                                        Dim objTo As IGraphicObject = (From go As IGraphicObject In
                                                                                   FlowsheetSurface.DrawingObjects Where go.Name = objToID).SingleOrDefault
                                        If objTo Is Nothing Then obj = (From go As IGraphicObject In
                                                                                    FlowsheetSurface.DrawingObjects Where go.Name = xel2.@AttachedToObjID).SingleOrDefault
                                        If Not obj Is Nothing And Not objTo Is Nothing Then RestoreEnergyConnectorLink(obj, objTo, Sub() FlowsheetSurface.ConnectObject(CType(obj, GraphicObject), CType(objTo, GraphicObject), -1, CInt(xel2.@AttachedToConnIndex)))
                                    End If
                                End If
                            Next
                        End If
                    End If
                End If
            Catch ex As Exception
                excs.Add(New Exception(L10n.T("Error Loading Flowsheet Object Connection Information"), ex))
            End Try
        Next
        For Each kv In portNames
            kv.Key.ConnectorName = kv.Value
        Next

    End Sub

    ''' <summary>
    ''' Restores the link from a unit operation's EnergyConnector to an energy stream through
    ''' <see cref="GraphicsSurface.RestoreEnergyConnectorLink"/>; a link the unit no longer accepts is skipped
    ''' with a warning and the load goes on.
    ''' </summary>
    Private Sub RestoreEnergyConnectorLink(obj As IGraphicObject, objTo As IGraphicObject, connect As Action)

        Dim warning = GraphicsSurface.RestoreEnergyConnectorLink(obj, objTo, connect)
        If warning IsNot Nothing Then ShowMessage(warning, IFlowsheet.MessageType.Warning)

    End Sub

    Sub AddTables(data As List(Of XElement), excs As Concurrent.ConcurrentBag(Of Exception))

        For Each xel As XElement In data
            Try
                ' An empty <GraphicObject/> carries nothing to read. Files written by older versions contain
                ' one - the FOSSEE flowsheets do - and dereferencing its missing children failed the load of
                ' the whole flowsheet: four NullReferenceExceptions, none of them about a real object.
                If xel.Element("Type") Is Nothing OrElse xel.Element("ObjectType") Is Nothing Then Continue For
                xel.Element("Type").Value = xel.Element("Type").Value.Replace("Microsoft.MSDN.Samples.GraphicObjects", "DWSIM.DrawingTools.GraphicObjects")
                xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("OT_Ajuste", "OT_Adjust")
                xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("OT_Especificacao", "OT_Spec")
                xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("OT_Reciclo", "OT_Recycle")
                xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("GO_Texto", "GO_Text")
                xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("GO_Figura", "GO_Image")
                Dim obj As IGraphicObject = Nothing
                Dim t As Type = Type.GetType(xel.Element("Type").Value, False)
                If Not t Is Nothing Then obj = CType(Activator.CreateInstance(t), IGraphicObject)
                If obj Is Nothing Then obj = GraphicObject.ReturnInstance(xel.Element("Type").Value)
                If Not obj Is Nothing Then
                    DirectCast(obj, ICustomXMLSerialization).LoadData(xel.Elements.ToList)
                    If TypeOf obj Is TableGraphic Then
                        DirectCast(obj, TableGraphic).Flowsheet = Me
                        If obj.Name = "" Then obj.Name = obj.Tag
                        FlowsheetSurface.DrawingObjects.Add(obj)
                        GraphicObjects.Add(obj.Name, obj)
                    End If
                End If
            Catch ex As Exception
                excs.Add(New Exception(L10n.T("Error Loading Flowsheet Graphic Objects"), ex))
            End Try
        Next

    End Sub


    Sub AddSimulationObjects(objlist As Concurrent.ConcurrentBag(Of ISimulationObject), excs As Concurrent.ConcurrentBag(Of Exception))

        For Each obj In objlist
            Try
                SimulationObjects.Add(obj.Name, obj)
            Catch ex As Exception
                excs.Add(New Exception(L10n.T("Error Loading Unit Operation Information"), ex))
            End Try
        Next

        For Each so As ISimulationObject In SimulationObjects.Values
            Try
                If TryCast(so, Adjust) IsNot Nothing Then
                    Dim so2 As Adjust = CType(so, Adjust)
                    If SimulationObjects.ContainsKey(so2.ManipulatedObjectData.ID) Then
                        so2.ManipulatedObject = CType(SimulationObjects(so2.ManipulatedObjectData.ID), SharedClasses.UnitOperations.BaseClass)
                        DirectCast(so2.GraphicObject, AdjustGraphic).ConnectedToMv = CType(so2.ManipulatedObject.GraphicObject, GraphicObject)
                    End If
                    If SimulationObjects.ContainsKey(so2.ControlledObjectData.ID) Then
                        so2.ControlledObject = CType(SimulationObjects(so2.ControlledObjectData.ID), SharedClasses.UnitOperations.BaseClass)
                        DirectCast(so2.GraphicObject, AdjustGraphic).ConnectedToCv = CType(so2.ControlledObject.GraphicObject, GraphicObject)
                    End If
                    If SimulationObjects.ContainsKey(so2.ReferencedObjectData.ID) Then
                        so2.ReferenceObject = CType(SimulationObjects(so2.ReferencedObjectData.ID), SharedClasses.UnitOperations.BaseClass)
                        DirectCast(so2.GraphicObject, AdjustGraphic).ConnectedToRv = CType(so2.ReferenceObject.GraphicObject, GraphicObject)
                    End If
                End If
                If TryCast(so, Spec) IsNot Nothing Then
                    Dim so2 As Spec = CType(so, Spec)
                    If SimulationObjects.ContainsKey(so2.TargetObjectData.ID) Then
                        so2.TargetObject = CType(SimulationObjects(so2.TargetObjectData.ID), SharedClasses.UnitOperations.BaseClass)
                        DirectCast(so2.GraphicObject, SpecGraphic).ConnectedToTv = CType(so2.TargetObject.GraphicObject, GraphicObject)
                    End If
                    If SimulationObjects.ContainsKey(so2.SourceObjectData.ID) Then
                        so2.SourceObject = CType(SimulationObjects(so2.SourceObjectData.ID), SharedClasses.UnitOperations.BaseClass)
                        DirectCast(so2.GraphicObject, SpecGraphic).ConnectedToSv = CType(so2.SourceObject.GraphicObject, GraphicObject)
                    End If
                End If
                If TryCast(so, InformationCarrier) IsNot Nothing Then
                    Dim so2 As InformationCarrier = so
                    If SimulationObjects.ContainsKey(so2.SourceObjectData.ID) Then
                        so2.SourceObject = SimulationObjects(so2.SourceObjectData.ID)
                        DirectCast(so2.GraphicObject, InformationCarrierGraphic).ConnectedToSv = so2.SourceObject.GraphicObject
                    End If
                    If SimulationObjects.ContainsKey(so2.TargetObjectData.ID) Then
                        so2.TargetObject = SimulationObjects(so2.TargetObjectData.ID)
                        DirectCast(so2.GraphicObject, InformationCarrierGraphic).ConnectedToTv = so2.TargetObject.GraphicObject
                    End If
                    If SimulationObjects.ContainsKey(so2.TargetObjectData2.ID) Then
                        so2.TargetObject2 = SimulationObjects(so2.TargetObjectData2.ID)
                        DirectCast(so2.GraphicObject, InformationCarrierGraphic).ConnectedToTv2 = so2.TargetObject2.GraphicObject
                    End If
                    If SimulationObjects.ContainsKey(so2.TargetObjectData3.ID) Then
                        so2.TargetObject3 = SimulationObjects(so2.TargetObjectData3.ID)
                        DirectCast(so2.GraphicObject, InformationCarrierGraphic).ConnectedToTv3 = so2.TargetObject3.GraphicObject
                    End If
                End If
                If TryCast(so, CapeOpenUO) IsNot Nothing Then
                    DirectCast(so, CapeOpenUO).UpdateConnectors2()
                    DirectCast(so, CapeOpenUO).UpdatePortsFromConnectors()
                End If
            Catch ex As Exception
                excs.Add(New Exception(L10n.T("Error Loading Unit Operation Connection Information"), ex))
            End Try
        Next

    End Sub

    Public Property AvailableCompounds As New Dictionary(Of String, ICompoundConstantProperties) Implements IFlowsheet.AvailableCompounds

    Public Sub Initialize() Implements IFlowsheet.Initialize

        Dim calculatorassembly = System.Reflection.Assembly.Load("DWSIM.Thermodynamics")
        Dim unitopassembly = System.Reflection.Assembly.Load("DWSIM.UnitOperations")

        AddHandler AppDomain.CurrentDomain.AssemblyResolve, New ResolveEventHandler(AddressOf LoadFromExtensionsFolder)

        FileDatabaseProvider.CreateDatabase()

        DynamicsManager.ToggleDynamicMode = Function()
                                                DynamicMode = Not DynamicMode
                                                Return DynamicMode
                                            End Function

        FlowsheetSurface.DrawPropertyList = Options.DisplayCornerPropertyList
        FlowsheetSurface.DrawFloatingTable = Options.DisplayFloatingPropertyTables

        ReactionSets.Add("DefaultSet", New ReactionSet("DefaultSet", "Default Set", ""))

        AddExternalUOs()
        AddSystemsOfUnits()
        'AddDefaultProperties()

        If ObjectList.Count = 0 Then

            Dim aTypeList As New List(Of Type)

            ' Calculator assembly (DWSIM.Thermodynamics) - filter: implements ISimulationObject
            Try
                Dim calcTypes As Type()
                If GlobalSettings.Settings.RunningPlatform() = Settings.Platform.Linux Then
                    calcTypes = calculatorassembly.GetExportedTypes()
                Else
                    calcTypes = calculatorassembly.GetTypes()
                End If
                aTypeList.AddRange(calcTypes.Where(Function(x) If(x.GetInterface("DWSIM.Interfaces.ISimulationObject") IsNot Nothing, True, False)))
            Catch ex As System.Reflection.ReflectionTypeLoadException
                ' Recover types that loaded successfully; skip the ones that failed
                aTypeList.AddRange(ex.Types.Where(Function(t) t IsNot Nothing AndAlso
                    t.GetInterface("DWSIM.Interfaces.ISimulationObject") IsNot Nothing))
                Logging.Logger.LogError("Initialize - partial type load from " & calculatorassembly.FullName, ex)
            End Try

            ' Unit operations assembly (DWSIM.UnitOperations) - filter: ISimulationObject, not abstract, not external
            Try
                Dim uoTypes As Type()
                If GlobalSettings.Settings.RunningPlatform() = Settings.Platform.Linux Then
                    uoTypes = unitopassembly.GetExportedTypes()
                Else
                    uoTypes = unitopassembly.GetTypes()
                End If
                aTypeList.AddRange(uoTypes.Where(Function(x) If(x.GetInterface("DWSIM.Interfaces.ISimulationObject") IsNot Nothing And
                                                                   Not x.IsAbstract And x.GetInterface("DWSIM.Interfaces.IExternalUnitOperation") Is Nothing, True, False)))
            Catch ex As System.Reflection.ReflectionTypeLoadException
                ' Recover types that loaded successfully; skip the ones that failed
                aTypeList.AddRange(ex.Types.Where(Function(t) t IsNot Nothing AndAlso
                    t.GetInterface("DWSIM.Interfaces.ISimulationObject") IsNot Nothing AndAlso
                    Not t.IsAbstract AndAlso t.GetInterface("DWSIM.Interfaces.IExternalUnitOperation") Is Nothing))
                Logging.Logger.LogError("Initialize - partial type load from " & unitopassembly.FullName, ex)
            End Try

            For Each item In aTypeList.OrderBy(Function(x) x.Name)
                If Not item.IsAbstract Then
                    Dim obj = DirectCast(Activator.CreateInstance(item), Interfaces.ISimulationObject)
                    ObjectList.Add(obj.GetDisplayName(), obj)
                End If
            Next

            For Each item In ExternalUnitOperations.Values.OrderBy(Function(x) x.Name)
                ObjectList.Add(item.Name, item)
            Next

        End If

        If Not SupressDataLoading Then

            AddPropPacks()

            Dim addedcomps As New List(Of String)
            Dim casnumbers As New List(Of String)

            Dim tc = TaskHelper.Run(Sub()
                                        Dim csdb As New Databases.ChemSep
                                        Dim cpa() As ConstantProperties
                                        csdb.Load()
                                        cpa = csdb.Transfer()
                                        For Each cp As ConstantProperties In cpa
                                            If Not AvailableCompounds.ContainsKey(cp.Name) Then AvailableCompounds.Add(cp.Name, cp)
                                        Next
                                        Dim cpdb As New Databases.CoolProp
                                        cpdb.Load()
                                        cpa = cpdb.Transfer()
                                        addedcomps = AvailableCompounds.Keys.Select(Function(x) x.ToLower).ToList()
                                        For Each cp As ConstantProperties In cpa
                                            If Not addedcomps.Contains(cp.Name.ToLower) Then AvailableCompounds.Add(cp.Name, cp)
                                        Next
                                        Dim bddb As New Databases.Biodiesel
                                        bddb.Load()
                                        cpa = bddb.Transfer()
                                        addedcomps = AvailableCompounds.Keys.Select(Function(x) x.ToLower).ToList()
                                        For Each cp As ConstantProperties In cpa
                                            If Not addedcomps.Contains(cp.Name.ToLower) Then AvailableCompounds.Add(cp.Name, cp)
                                        Next
                                        Dim chedl As New Databases.ChEDL_Thermo
                                        chedl.Load()
                                        cpa = chedl.Transfer().ToArray()
                                        addedcomps = AvailableCompounds.Keys.Select(Function(x) x.ToLower).ToList()
                                        casnumbers = AvailableCompounds.Values.Select(Function(x) x.CAS_Number).ToList()
                                        For Each cp As ConstantProperties In cpa
                                            If Not addedcomps.Contains(cp.Name.ToLower) And Not addedcomps.Contains(cp.Name) Then
                                                If Not casnumbers.Contains(cp.CAS_Number) Then
                                                    If Not AvailableCompounds.ContainsKey(cp.Name) Then AvailableCompounds.Add(cp.Name, cp)
                                                End If
                                            End If
                                        Next
                                        Dim elec As New Databases.Electrolyte
                                        elec.Load()
                                        cpa = elec.Transfer().ToArray()
                                        addedcomps = AvailableCompounds.Keys.Select(Function(x) x.ToLower).ToList()
                                        For Each cp As ConstantProperties In cpa
                                            If Not addedcomps.Contains(cp.Name.ToLower) AndAlso Not AvailableCompounds.ContainsKey(cp.Name) Then AvailableCompounds.Add(cp.Name, cp)
                                        Next
                                        Dim comps = Databases.UserDB.LoadAdditionalCompounds()
                                        For Each cp As BaseClasses.ConstantProperties In comps
                                            If Not AvailableCompounds.ContainsKey(cp.Name) Then AvailableCompounds.Add(cp.Name, cp)
                                        Next
                                        Using filestr As Stream = Assembly.GetAssembly(elec.GetType).GetManifestResourceStream("DWSIM.Thermodynamics.FoodProp.xml")
                                            Dim fcomps = Databases.UserDB.ReadComps(filestr)
                                            For Each cp As BaseClasses.ConstantProperties In fcomps
                                                cp.CurrentDB = "FoodProp"
                                                If Not AvailableCompounds.ContainsKey(cp.Name) Then AvailableCompounds.Add(cp.Name, cp)
                                            Next
                                        End Using
                                        csdb.Dispose()
                                        cpdb.Dispose()
                                        chedl.Dispose()
                                    End Sub)

            tc.Wait()

        End If

        'LoadExtenders()

    End Sub

    Public Sub Reset() Implements IFlowsheet.Reset

        SimulationObjects.Clear()
        GraphicObjects.Clear()
        FlowsheetSurface.DrawingObjects.Clear()
        SelectedCompounds.Clear()
        Options = New SharedClasses.DWSIM.Flowsheet.FlowsheetVariables()
        FlowsheetSurface.Zoom = 1.0#

    End Sub

    Public Property ErrorMessage As String Implements IFlowsheet.ErrorMessage

    Public Function GetDockPanel() As Object Implements IFlowsheet.GetDockPanel
        Return Nothing
    End Function

    Public Function GetFlowsheetBag() As IFlowsheetBag Implements IFlowsheet.GetFlowsheetBag
        Return CType(Me, IFlowsheetBag)
    End Function

    ''' <summary>
    ''' Creates an attached utility of the given type.
    ''' </summary>
    ''' <remarks>
    ''' This used to return Nothing, which meant a simulation carrying attached utilities lost them
    ''' on load here: the loader asks for one per stored utility, and a null one is dropped along
    ''' with the properties it contributes to its object. The Windows host overrides this with its
    ''' own windows; the ones returned here have no interface and hold the same data.
    ''' </remarks>
    ''' <summary>
    ''' Opens the page in the system browser. A host that can draw a page itself overrides this
    ''' and docks it beside the flowsheet instead.
    ''' </summary>
    Public Overridable Sub DisplayWebPanel(title As String, url As String) Implements IFlowsheet.DisplayWebPanel

        Try
            Process.Start(New ProcessStartInfo(url) With {.UseShellExecute = True})
        Catch ex As Exception
            ShowMessage(L10n.T("{0}: open {1}", title, url), IFlowsheet.MessageType.Information)
        End Try

    End Sub

    Public Overridable Function GetUtility(uttype As Enums.FlowsheetUtility) As IAttachedUtility Implements IFlowsheet.GetUtility

        Select Case uttype
            Case FlowsheetUtility.PhaseEnvelope
                Return New Utilities.PhaseEnvelopeUtility()
            Case FlowsheetUtility.PhaseEnvelopeBinary
                Return New Utilities.BinaryEnvelopeUtility()
            Case FlowsheetUtility.PhaseEnvelopeTernary
                Return New Utilities.TernaryEnvelopeUtility()
            Case FlowsheetUtility.NaturalGasHydrates
                Return New Utilities.HydratesUtility()
            Case FlowsheetUtility.TrueCriticalPoint
                Return New Utilities.TrueCriticalPointUtility()
            Case FlowsheetUtility.PSVSizing
                Return New Utilities.PSVSizingUtility()
            Case FlowsheetUtility.SeparatorSizing
                Return New Utilities.SeparatorSizingUtility()
            Case FlowsheetUtility.PetroleumProperties
                Return New Utilities.PetroleumColdFlowUtility()
            Case FlowsheetUtility.PureCompoundProperties
                Return New Utilities.PureCompoundPropertiesUtility()
            Case FlowsheetUtility.DistillationCurves
                Return New DWSIM.Thermodynamics.Utilities.PetroleumProperties.DistillationCurvesUtility()
            Case FlowsheetUtility.Depressurization
                Return New Utilities.DepressurizationUtility()
            Case FlowsheetUtility.ColumnInternals
                'lives in the runner assembly, which references this one; found by name in whatever assembly carries it
                Return CreateUtilityByName("DWSIM.Automation.DynamicRunner.ColumnInternals.ColumnInternalsUtility")
            Case Else
                Return Nothing
        End Select

    End Function

    ''' <summary>Instantiates a utility class by its full name from the assemblies already loaded.</summary>
    Private Shared Function CreateUtilityByName(typeName As String) As IAttachedUtility
        For Each asm In AppDomain.CurrentDomain.GetAssemblies()
            Try
                Dim t = asm.GetType(typeName, False)
                If t IsNot Nothing Then Return TryCast(Activator.CreateInstance(t), IAttachedUtility)
            Catch
            End Try
        Next
        Return Nothing
    End Function

    Public Property MasterFlowsheet As IFlowsheet Implements IFlowsheet.MasterFlowsheet

    Public Property MasterUnitOp As ISimulationObject Implements IFlowsheet.MasterUnitOp

    Public Property Message As String Implements IFlowsheet.Message

    Public Property MobileCompatibilityMode As Boolean Implements IFlowsheet.MobileCompatibilityMode

    Public MustOverride Sub RunCodeOnUIThread(act As Action) Implements IFlowsheet.RunCodeOnUIThread

    Public MustOverride Sub SetMessageListener(act As Action(Of String, IFlowsheet.MessageType)) Implements IFlowsheet.SetMessageListener

    Public Property Solved As Boolean Implements IFlowsheet.Solved

    Public Sub UpdateSpreadsheet(act As Action) Implements IFlowsheet.UpdateSpreadsheet
        If Not act Is Nothing Then act.Invoke()
    End Sub

    Public MustOverride Sub UpdateInformation() Implements IFlowsheet.UpdateInformation

    Public MustOverride Sub UpdateInterface() Implements IFlowsheet.UpdateInterface

    Public ReadOnly Property UtilityPlugins As Dictionary(Of String, IUtilityPlugin) Implements IFlowsheet.UtilityPlugins
        Get
            Return Nothing
        End Get
    End Property

    Public Sub WriteSpreadsheetVariables(act As Action) Implements IFlowsheet.WriteSpreadsheetVariables
        If Not act Is Nothing Then act.Invoke()
    End Sub

    Public Sub ProcessScripts(ByVal sourceevent As Enums.Scripts.EventType, ByVal sourceobj As Enums.Scripts.ObjectType, ByVal sourceobjname As String) Implements IFlowsheet.ProcessScripts

        For Each scr As Script In Scripts.Values
            If scr.Linked And scr.LinkedEventType = sourceevent And scr.LinkedObjectType = sourceobj And scr.LinkedObjectName = sourceobjname Then
                If scr.LinkedObjectName <> "" Then
                    ShowMessage(L10n.T("Running script '{0}' for event '{1}', linked to '{2}'...", scr.Title, scr.LinkedEventType.ToString, SimulationObjects(scr.LinkedObjectName).GraphicObject.Tag), IFlowsheet.MessageType.Information)
                Else
                    ShowMessage(L10n.T("Running script '{0}' for event '{1}'", scr.Title, scr.LinkedEventType.ToString), IFlowsheet.MessageType.Information)
                End If
                If scr.PythonInterpreter = Enums.Scripts.Interpreter.IronPython Then
                    RunScript_IronPython(scr.ScriptText)
                Else
                    RunScript_PythonNET(scr.ScriptText)
                End If
            End If
        Next

    End Sub


    Public Function LoadZippedXML(pathtofile As String) As XDocument

        Dim pathtosave As String = Path.Combine(IO.Path.GetTempPath(), Guid.NewGuid().ToString())

        Directory.CreateDirectory(pathtosave)

        Dim fullname As String = ""
        Dim dbfile As String = ""

        Using stream As ZipInputStream = New ZipInputStream(File.OpenRead(pathtofile))
            stream.Password = Nothing
            Dim entry As ZipEntry
Label_00CC:
            entry = stream.GetNextEntry()
            Do While (Not entry Is Nothing)
                Dim fileName As String = Path.GetFileName(entry.Name)
                If (fileName <> String.Empty) Then
                    Using stream2 As FileStream = File.Create(Path.Combine(pathtosave, Path.GetFileName(entry.Name)))
                        Dim count As Integer = 2048
                        Dim buffer As Byte() = New Byte(2048) {}
                        Do While True
                            count = stream.Read(buffer, 0, buffer.Length)
                            If (count <= 0) Then
                                Dim extension = Path.GetExtension(entry.Name).ToLower()
                                If extension = ".xml" Then
                                    fullname = Path.Combine(pathtosave, Path.GetFileName(entry.Name))
                                ElseIf extension = ".db" Then
                                    dbfile = Path.Combine(pathtosave, Path.GetFileName(entry.Name))
                                End If
                                GoTo Label_00CC
                            End If
                            stream2.Write(buffer, 0, count)
                        Loop
                    End Using
                End If
                entry = stream.GetNextEntry
            Loop
        End Using

        Dim xdoc = XDocument.Load(fullname)
        LoadFromXML(xdoc)
        FilePath = pathtofile
        Options.FilePath = pathtofile
        If File.Exists(dbfile) Then
            Try
                FileDatabaseProvider.LoadDatabase(dbfile)
            Catch ex As Exception
            Finally
                File.Delete(dbfile)
            End Try
        End If
        File.Delete(fullname)

        Try
            Directory.Delete(pathtosave, True)
        Catch ex As Exception
        End Try

        Return xdoc

    End Function

    Public Shared Function LoadZippedXMLDoc(pathtofile As String) As XDocument

        Dim pathtosave As String = Path.Combine(IO.Path.GetTempPath(), Guid.NewGuid().ToString())

        Directory.CreateDirectory(pathtosave)

        Dim fullname As String = ""

        Using stream As ZipInputStream = New ZipInputStream(File.OpenRead(pathtofile))
            stream.Password = Nothing
            Dim entry As ZipEntry
Label_00CC:
            entry = stream.GetNextEntry()
            Do While (Not entry Is Nothing)
                Dim fileName As String = Path.GetFileName(entry.Name)
                If (fileName <> String.Empty) Then
                    Using stream2 As FileStream = File.Create(Path.Combine(pathtosave, Path.GetFileName(entry.Name)))
                        Dim count As Integer = 2048
                        Dim buffer As Byte() = New Byte(2048) {}
                        Do While True
                            count = stream.Read(buffer, 0, buffer.Length)
                            If (count <= 0) Then
                                Dim extension = Path.GetExtension(entry.Name).ToLower()
                                If extension = ".xml" Then
                                    fullname = Path.Combine(pathtosave, Path.GetFileName(entry.Name))
                                End If
                                GoTo Label_00CC
                            End If
                            stream2.Write(buffer, 0, count)
                        Loop
                    End Using
                End If
                entry = stream.GetNextEntry
            Loop
        End Using

        Dim xdoc = XDocument.Load(fullname)
        File.Delete(fullname)

        Try
            Directory.Delete(pathtosave, True)
        Catch ex As Exception
        End Try

        Return xdoc

    End Function


    Shared Function IsZipFilePasswordProtected(ByVal ZipFile As String) As Boolean
        Using fsIn As New FileStream(ZipFile, FileMode.Open, FileAccess.Read)
            Using zipInStream As New ZipInputStream(fsIn)
                Dim zEntry As ZipEntry = zipInStream.GetNextEntry()
                Return zEntry.IsCrypted
            End Using
        End Using
    End Function

    Public Shared Sub AddPropPacks()

        If AvailablePropPacks.Count > 0 Then Exit Sub

        Dim plist As New Concurrent.BlockingCollection(Of PropertyPackage)

        Dim t1 = TaskHelper.Run(Sub()

                                    Dim CPPP As CoolPropPropertyPackage = New CoolPropPropertyPackage()
                                    CPPP.ComponentName = "CoolProp"
                                    plist.Add(CPPP)

                                    Dim CPIPP As New CoolPropIncompressiblePurePropertyPackage()
                                    CPIPP.ComponentName = "CoolProp (Incompressible Fluids)"
                                    CPIPP.ComponentDescription = "CoolProp (Incompressible Fluids)"
                                    plist.Add(CPIPP)

                                    Dim CPIMPP As New CoolPropIncompressibleMixturePropertyPackage()
                                    CPIMPP.ComponentName = "CoolProp (Incompressible Mixtures)"
                                    CPIMPP.ComponentDescription = "CoolProp (Incompressible Mixtures)"
                                    plist.Add(CPIMPP)

                                    Dim STPP As SteamTablesPropertyPackage = New SteamTablesPropertyPackage()
                                    STPP.ComponentName = "Steam Tables (IAPWS-IF97)"
                                    plist.Add(STPP)

                                    Dim SEAPP As SeawaterPropertyPackage = New SeawaterPropertyPackage()
                                    SEAPP.ComponentName = "Seawater IAPWS-08"
                                    plist.Add(SEAPP)

                                End Sub)

        Dim t2 = TaskHelper.Run(Sub()

                                    Dim PRPP As PengRobinsonPropertyPackage = New PengRobinsonPropertyPackage()
                                    PRPP.ComponentName = "Peng-Robinson (PR)"
                                    plist.Add(PRPP)

                                    Dim PRLKPP As PengRobinsonLKPropertyPackage = New PengRobinsonLKPropertyPackage()
                                    PRLKPP.ComponentName = "Peng-Robinson / Lee-Kesler (PR/LK)"
                                    plist.Add(PRLKPP)

                                End Sub)

        Dim t3 = TaskHelper.Run(Sub()

                                    Dim PRSV2PP As PRSV2PropertyPackage = New PRSV2PropertyPackage()
                                    PRSV2PP.ComponentName = "Peng-Robinson-Stryjek-Vera 2 (PRSV2-M)"
                                    plist.Add(PRSV2PP)

                                    Dim PRSV2PPVL As PRSV2VLPropertyPackage = New PRSV2VLPropertyPackage()
                                    PRSV2PPVL.ComponentName = "Peng-Robinson-Stryjek-Vera 2 (PRSV2-VL)"
                                    plist.Add(PRSV2PPVL)

                                End Sub)

        Dim t4 = TaskHelper.Run(Sub()

                                    Dim SRKPP As SRKPropertyPackage = New SRKPropertyPackage()
                                    SRKPP.ComponentName = "Soave-Redlich-Kwong (SRK)"
                                    plist.Add(SRKPP)

                                End Sub)

        Dim t6 = TaskHelper.Run(Sub()

                                    Dim UPP As UNIFACPropertyPackage = New UNIFACPropertyPackage()
                                    UPP.ComponentName = "UNIFAC"
                                    plist.Add(UPP)

                                End Sub)

        Dim t7 = TaskHelper.Run(Sub()

                                    Dim ULLPP As UNIFACLLPropertyPackage = New UNIFACLLPropertyPackage()
                                    ULLPP.ComponentName = "UNIFAC-LL"
                                    plist.Add(ULLPP)

                                End Sub)

        Dim t8 = TaskHelper.Run(Sub()

                                    Dim MUPP As MODFACPropertyPackage = New MODFACPropertyPackage()
                                    MUPP.ComponentName = "Modified UNIFAC (Dortmund)"
                                    plist.Add(MUPP)

                                End Sub)

        Dim t9 = TaskHelper.Run(Sub()

                                    Dim NUPP As NISTMFACPropertyPackage = New NISTMFACPropertyPackage()
                                    NUPP.ComponentName = "Modified UNIFAC (NIST)"
                                    plist.Add(NUPP)

                                End Sub)

        Dim t10 = TaskHelper.Run(Sub()

                                     Dim WPP As WilsonPropertyPackage = New WilsonPropertyPackage()
                                     WPP.ComponentName = "Wilson"
                                     plist.Add(WPP)

                                     Dim NRTLPP As NRTLPropertyPackage = New NRTLPropertyPackage()
                                     NRTLPP.ComponentName = "NRTL"
                                     plist.Add(NRTLPP)

                                     Dim UQPP As UNIQUACPropertyPackage = New UNIQUACPropertyPackage()
                                     UQPP.ComponentName = "UNIQUAC"
                                     plist.Add(UQPP)

                                     Dim CSLKPP As ChaoSeaderPropertyPackage = New ChaoSeaderPropertyPackage()
                                     CSLKPP.ComponentName = "Chao-Seader"
                                     plist.Add(CSLKPP)

                                     Dim GSLKPP As GraysonStreedPropertyPackage = New GraysonStreedPropertyPackage()
                                     GSLKPP.ComponentName = "Grayson-Streed"
                                     plist.Add(GSLKPP)

                                     Dim RPP As RaoultPropertyPackage = New RaoultPropertyPackage()
                                     RPP.ComponentName = "Raoult's Law"
                                     plist.Add(RPP)

                                     Dim LKPPP As LKPPropertyPackage = New LKPPropertyPackage()
                                     LKPPP.ComponentName = "Lee-Kesler-Plöcker"
                                     plist.Add(LKPPP)

                                 End Sub)

        Dim t11 = TaskHelper.Run(Sub()

                                     Dim ISPP As New IdealElectrolytePropertyPackage()
                                     plist.Add(ISPP)

                                     Dim BOPP As BlackOilPropertyPackage = New BlackOilPropertyPackage()
                                     BOPP.ComponentName = "Black Oil"
                                     plist.Add(BOPP)

                                     Dim GERGPP As GERG2008PropertyPackage = New GERG2008PropertyPackage()
                                     plist.Add(GERGPP)

                                     Dim PCSAFTPP As PCSAFT2PropertyPackage = New PCSAFT2PropertyPackage()
                                     plist.Add(PCSAFTPP)

                                 End Sub)

        Dim t12 = TaskHelper.Run(Sub()

                                     Dim PR78PP As PengRobinson1978PropertyPackage = New PengRobinson1978PropertyPackage()
                                     PR78PP.ComponentName = "Peng-Robinson 1978 (PR78)"
                                     plist.Add(PR78PP)

                                 End Sub)

        Dim t13 = TaskHelper.Run(Sub()

                                     Dim PR78Adv As PengRobinson1978AdvancedPropertyPackage = New PengRobinson1978AdvancedPropertyPackage()
                                     plist.Add(PR78Adv)

                                 End Sub)

        Dim t14 = TaskHelper.Run(Sub()

                                     Dim SRKAdv As SoaveRedlichKwongAdvancedPropertyPackage = New SoaveRedlichKwongAdvancedPropertyPackage()
                                     plist.Add(SRKAdv)

                                 End Sub)

        Task.WaitAll(t1, t2, t3, t4, t6, t7, t8, t9, t10, t11, t12, t13, t14)

        For Each pp In plist
            AvailablePropPacks.Add(DirectCast(pp, CapeOpen.ICapeIdentification).ComponentName, pp)
        Next

        'Reaktoro (Aqueous Electrolytes) lives in an assembly this one does not reference: load it by name,
        'skip it if it is missing.
        Try
            Dim rkType = Type.GetType("DWSIM.Thermodynamics.ReaktoroPropertyPackage.ReaktoroPropertyPackage, DWSIM.Thermodynamics.ReaktoroPropertyPackage", False)
            If rkType IsNot Nothing Then
                Dim rkpp = DirectCast(Activator.CreateInstance(rkType), IPropertyPackage)
                Dim rkname = DirectCast(rkpp, CapeOpen.ICapeIdentification).ComponentName
                If Not AvailablePropPacks.ContainsKey(rkname) Then AvailablePropPacks.Add(rkname, rkpp)
            End If
        Catch ex As Exception
            Logging.Logger.LogError("Property Package Loading (Reaktoro)", ex)
        End Try

        Dim otherpps = SharedClasses.Utility.LoadAdditionalPropertyPackages()

        For Each pp In otherpps
            If Not AvailablePropPacks.ContainsKey(DirectCast(pp, CapeOpen.ICapeIdentification).ComponentName) Then
                AvailablePropPacks.Add(DirectCast(pp, CapeOpen.ICapeIdentification).ComponentName, pp)
            Else
                Console.WriteLine(String.Format("Error adding External Property Package '{0}'. Check the 'ppacks' and 'extenders' folders for duplicate items.", pp.ComponentName))
            End If
        Next

        'Check if DWSIM is running in Portable/Mono mode, if not then load the CAPE-OPEN Wrapper Property Package.
        If Not GlobalSettings.Settings.IsRunningOnMono Then
            Dim COPP As CAPEOPENPropertyPackage = New CAPEOPENPropertyPackage()
            COPP.ComponentName = "CAPE-OPEN"
            AvailablePropPacks.Add(COPP.ComponentName.ToString, COPP)
        End If

    End Sub

    Sub AddExternalUOs()

        Dim otheruos = SharedClasses.Utility.LoadAdditionalUnitOperations()

        Dim unitopassembly = Assembly.Load("DWSIM.UnitOperations")

        Dim euolist As List(Of Interfaces.IExternalUnitOperation) = SharedClasses.Utility.GetUnitOperations(unitopassembly)

        otheruos.AddRange(euolist)

        For Each uo In otheruos
            If Not ExternalUnitOperations.ContainsKey(uo.Description) Then
                ExternalUnitOperations.Add(uo.Description, uo)
            Else
                Console.WriteLine(String.Format("Error adding External Unit Operation '{0}'. Check the 'unitops' and 'extenders' folders for duplicate items.", uo.Description))
            End If
        Next

    End Sub


    Function GetPropertyPackages(ByVal assmbly As Assembly) As List(Of Interfaces.IPropertyPackage)

        Dim availableTypes As New List(Of Type)()

        Try
            availableTypes.AddRange(assmbly.GetTypes())
        Catch ex As Exception
            Logging.Logger.LogError("Property Package Loading (CPUI)", ex)
        End Try

        Dim ppList As List(Of Type) = availableTypes.FindAll(Function(t) t.GetInterfaces().Contains(GetType(Interfaces.IPropertyPackage)) And Not t.IsAbstract)

        Return ppList.ConvertAll(Of Interfaces.IPropertyPackage)(Function(t As Type) TryCast(Activator.CreateInstance(t), Interfaces.IPropertyPackage))

    End Function

    Private Sub AddSystemsOfUnits()

        With Me.AvailableSystemsOfUnits

            .Add(New SystemsOfUnits.SI)
            .Add(New SystemsOfUnits.SI_ENG)
            .Add(New SystemsOfUnits.CGS)
            .Add(New SystemsOfUnits.English)
            .Add(New SystemsOfUnits.SIUnits_Custom1)
            .Add(New SystemsOfUnits.SIUnits_Custom2)
            .Add(New SystemsOfUnits.SIUnits_Custom3)
            .Add(New SystemsOfUnits.SIUnits_Custom4)
            .Add(New SystemsOfUnits.SIUnits_Custom5)

            Try
                Dim ujson = GlobalSettings.Settings.UserUnits
                If ujson IsNot Nothing AndAlso ujson.TrimStart().StartsWith("[") Then
                    Dim options = New Newtonsoft.Json.JsonSerializerSettings
                    options.StringEscapeHandling = Newtonsoft.Json.StringEscapeHandling.EscapeHtml
                    Dim userunits = Newtonsoft.Json.JsonConvert.DeserializeObject(Of List(Of SystemsOfUnits.Units))(ujson, options)
                    If userunits IsNot Nothing Then
                        Dim dontadd = New String() {"SI", "SI (Enginnering)", "CGS", "ENG", "C1", "C2", "C3", "C4", "C5"}
                        For Each unit In userunits
                            If Not dontadd.Contains(unit.Name) Then .Add(unit)
                        Next
                    End If
                End If
            Catch ex As Exception

            End Try

        End With

    End Sub

    Sub AddDefaultProperties()

        If (GlobalSettings.Settings.RunningPlatform() = Settings.Platform.Linux) Then

            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance)

        End If

        If Me.FlowsheetOptions.VisibleProperties.Count = 0 Then

            Dim calculatorassembly = System.Reflection.Assembly.Load("DWSIM.Thermodynamics")
            Dim unitopassembly = System.Reflection.Assembly.Load("DWSIM.UnitOperations")

            Dim aTypeList As New List(Of Type)
            aTypeList.AddRange(calculatorassembly.GetExportedTypes().Where(Function(x) If(x.GetInterface("DWSIM.Interfaces.ISimulationObject") IsNot Nothing, True, False)))
            aTypeList.AddRange(unitopassembly.GetExportedTypes().Where(Function(x) If(x.GetInterface("DWSIM.Interfaces.ISimulationObject") IsNot Nothing And
                                                                   Not x.IsAbstract And x.GetInterface("DWSIM.Interfaces.IExternalUnitOperation") Is Nothing, True, False)))

            For Each item In aTypeList.OrderBy(Function(x) x.Name)
                If Not item.IsAbstract Then
                    Dim obj = DirectCast(Activator.CreateInstance(item), Interfaces.ISimulationObject)
                    obj.SetFlowsheet(Me)
                    Me.FlowsheetOptions.VisibleProperties(item.Name) = obj.GetDefaultProperties.ToList
                    obj = Nothing
                End If
            Next

            For Each obj In ExternalUnitOperations.Values
                obj.SetFlowsheet(Me)
                Me.FlowsheetOptions.VisibleProperties(obj.GetType.Name) = DirectCast(obj, ISimulationObject).GetDefaultProperties().ToList()
            Next

        End If

    End Sub

    Public Function GetSpreadsheetData(range As String) As List(Of String()) Implements IFlowsheet.GetSpreadsheetData

        Return RetrieveSpreadsheetData.Invoke(range)

    End Function

    Public Function GetSpreadsheetFormat(range As String) As List(Of String()) Implements IFlowsheet.GetSpreadsheetFormat

        Return RetrieveSpreadsheetFormat.Invoke(range)

    End Function

    Public Property Scripts As New Dictionary(Of String, IScript) Implements IFlowsheet.Scripts

    Public Property Charts As Dictionary(Of String, IChart) = New Dictionary(Of String, IChart) Implements IFlowsheet.Charts

    Public Property StoredSolutions As Dictionary(Of String, List(Of XElement)) = New Dictionary(Of String, List(Of XElement)) Implements IFlowsheet.StoredSolutions

    Public Property ExternalSolvers As Dictionary(Of String, IExternalSolverIdentification) = New Dictionary(Of String, IExternalSolverIdentification) Implements IFlowsheet.ExternalSolvers

    Public Property FileDatabaseProvider As IFileDatabaseProvider = New FileStorage.FileDatabaseProvider Implements IFlowsheet.FileDatabaseProvider

    Public Property WatchItems As List(Of IWatchItem) = New List(Of IWatchItem) Implements IFlowsheet.WatchItems

    Public Sub RunScript(ScriptID As String)
        Dim script = Scripts(ScriptID)
        PythonPreprocessor?.Invoke(script.ScriptText)
        If script.PythonInterpreter = Enums.Scripts.Interpreter.IronPython Then
            RunScript_IronPython(script.ScriptText)
        Else
            RunScript_PythonNET(script.ScriptText)
        End If
    End Sub

    Public Async Sub RunScriptAsync(ScriptID As String)
        Await TaskHelper.Run(Sub() RunScript(ScriptID))
    End Sub

    Private Sub RunScript_IronPython(scripttext As String)

        Dim scope As Microsoft.Scripting.Hosting.ScriptScope
        Dim engine As Microsoft.Scripting.Hosting.ScriptEngine

        Dim opts As New Dictionary(Of String, Object)()
        opts("Frames") = Microsoft.Scripting.Runtime.ScriptingRuntimeHelpers.True

        ' The standard streams are built while the language loads, and they take their encoding
        ' from the console. A GUI process reports a legacy code page there, which .NET (Core)
        ' cannot describe, and the language then fails to load. Handing the runtime UTF-8 streams
        ' before asking it for the engine keeps that out of the picture.
        Dim runtime = IronPython.Hosting.Python.CreateRuntime(opts)

        runtime.IO.SetOutput(New FlowsheetLogTextStream(Me), UTF8Encoding.UTF8)
        runtime.IO.SetErrorOutput(New FlowsheetLogTextStream(Me), UTF8Encoding.UTF8)
        runtime.IO.SetInput(New MemoryStream(), UTF8Encoding.UTF8)

        engine = IronPython.Hosting.Python.GetEngine(runtime)

        SharedClasses.Scripting.IronPythonHost.Prepare(engine)

        engine.Runtime.LoadAssembly(GetType(System.String).Assembly)
        engine.Runtime.LoadAssembly(GetType(Thermodynamics.BaseClasses.ConstantProperties).Assembly)
        engine.Runtime.LoadAssembly(GetType(Drawing.SkiaSharp.GraphicsSurface).Assembly)
        scope = engine.CreateScope()
        scope.SetVariable("Plugins", UtilityPlugins)
        scope.SetVariable("Flowsheet", Me)
        scope.SetVariable("Application", GetApplicationObject)
        If GetSpreadsheetObjectFunc IsNot Nothing Then
            scope.SetVariable("Spreadsheet", GetSpreadsheetObjectFunc.Invoke())
        End If
        Dim Solver As New FlowsheetSolver.FlowsheetSolver
        scope.SetVariable("Solver", Solver)
        For Each obj As ISimulationObject In SimulationObjects.Values
            scope.SetVariable(obj.GraphicObject.Tag.Replace("-", "_"), obj)
        Next
        Dim txtcode As String = scripttext
        Dim source As Microsoft.Scripting.Hosting.ScriptSource = engine.CreateScriptSourceFromString(txtcode, Microsoft.Scripting.SourceCodeKind.Statements)
        Try
            source.Execute(scope)
        Catch ex As Exception
            Dim ops As ExceptionOperations = engine.GetService(Of ExceptionOperations)()
            ShowMessage(L10n.T("Error running script: {0}", ops.FormatException(ex).ToString), IFlowsheet.MessageType.GeneralError)
        Finally
            engine.Runtime.Shutdown()
            engine = Nothing
            scope = Nothing
            source = Nothing
        End Try

    End Sub

    Private Sub RunScript_PythonNET(scripttext As String)

        If GlobalSettings.Settings.RunningPlatform <> Settings.Platform.Windows Then

            If Not GlobalSettings.Settings.PythonInitialized AndAlso PythonEngine.IsInitialized Then
                ' inside a Python process: adopt the interpreter of the host
                GlobalSettings.Settings.InitializePythonEnvironment()
            End If

            If Not GlobalSettings.Settings.PythonInitialized Then

                Runtime.PythonDLL = GlobalSettings.Settings.PythonPath
                PythonEngine.Initialize()
                GlobalSettings.Settings.PythonInitialized = True
                PythonEngine.BeginAllowThreads()

            End If

            Using Py.GIL

                Dim savedStreams As Object() = Nothing

                Try

                    Dim sys As Object = Py.Import("sys")

                    ' capture what the script prints; the Finally below gives the interpreter its own streams back
                    Dim pyio As Object = Py.Import("io")
                    savedStreams = New Object() {sys.stdout, sys.stderr}
                    sys.stdout = pyio.StringIO()
                    sys.stderr = pyio.StringIO()

                    Dim locals As New PyDict()

                    locals.SetItem("Plugins", UtilityPlugins.ToPython)
                    locals.SetItem("Flowsheet", Me.ToPython)
                    Try
                        locals.SetItem("Spreadsheet", (GetSpreadsheetObjectFunc.Invoke()).ToPython)
                    Catch ex As Exception
                    End Try
                    Dim Solver As New FlowsheetSolver.FlowsheetSolver
                    locals.SetItem("Solver", Solver.ToPython)

                    If Not GlobalSettings.Settings.IsRunningOnMono() Then
                        locals.SetItem("Application", GetApplicationObject.ToPython)
                    End If

                    PythonEngine.Exec(scripttext, Nothing, locals)

                    If Not GlobalSettings.Settings.IsRunningOnMono() Then
                        ShowMessage(sys.stdout.getvalue().ToString, IFlowsheet.MessageType.Information)
                    End If

                Catch ex As Exception

                    ShowMessage(L10n.T("Error running script: {0}", ex.Message.ToString), IFlowsheet.MessageType.GeneralError)

                Finally

                    If savedStreams IsNot Nothing Then
                        Dim sysmodule As Object = Py.Import("sys")
                        sysmodule.stdout = savedStreams(0)
                        sysmodule.stderr = savedStreams(1)
                    End If

                End Try

            End Using

        Else

            GlobalSettings.Settings.InitializePythonEnvironment()

            Using Py.GIL

                Dim savedStreams As Object() = Nothing

                Try

                    Dim sys As Object = Py.Import("sys")

                    'If Not GlobalSettings.Settings.IsRunningOnMono() Then
                    ' capture what the script prints; the Finally below gives the interpreter its own streams back
                    Dim pyio As Object = Py.Import("io")
                    savedStreams = New Object() {sys.stdout, sys.stderr}
                    sys.stdout = pyio.StringIO()
                    sys.stderr = pyio.StringIO()
                    'End If

                    Dim locals As New PyDict()

                    locals.SetItem("Plugins", UtilityPlugins.ToPython)
                    locals.SetItem("Flowsheet", Me.ToPython)
                    Try
                        locals.SetItem("Spreadsheet", (GetSpreadsheetObjectFunc.Invoke()).ToPython)
                    Catch ex As Exception
                    End Try
                    Dim Solver As New FlowsheetSolver.FlowsheetSolver
                    locals.SetItem("Solver", Solver.ToPython)

                    If Not GlobalSettings.Settings.IsRunningOnMono() Then
                        locals.SetItem("Application", GetApplicationObject.ToPython)
                    End If

                    PythonEngine.Exec(scripttext, Nothing, locals)

                    If Not GlobalSettings.Settings.IsRunningOnMono() Then
                        ShowMessage(sys.stdout.getvalue().ToString, IFlowsheet.MessageType.Information)
                    End If

                Catch ex As Exception

                    ShowMessage(L10n.T("Error running script: {0}", ex.ToString), IFlowsheet.MessageType.GeneralError)

                Finally

                    If savedStreams IsNot Nothing Then
                        Dim sysmodule As Object = Py.Import("sys")
                        sysmodule.stdout = savedStreams(0)
                        sysmodule.stderr = savedStreams(1)
                    End If

                End Try

            End Using

        End If

    End Sub

    Private Class FlowsheetLogTextStream

        Inherits MemoryStream
        Private target As FlowsheetBase

        Public Sub New(ByVal target As FlowsheetBase)
            Me.target = target
        End Sub

        Public Overrides Sub Write(ByVal buffer As Byte(), ByVal offset As Integer, ByVal count As Integer)
            Dim output As String = Encoding.UTF8.GetString(buffer, offset, count)
            If output.Trim().Length > 0 Then
                Console.WriteLine(output)
                target.ShowMessage(output, IFlowsheet.MessageType.Information)
            End If
        End Sub

    End Class

    Public MustOverride Function GetApplicationObject() As Object Implements IFlowsheet.GetApplicationObject

    Public Function GetFlowsheetSurfaceWidth() As Integer Implements IFlowsheet.GetFlowsheetSurfaceWidth
        Return FlowsheetSurface.Size.Width
    End Function

    Public Function GetFlowsheetSurfaceHeight() As Integer Implements IFlowsheet.GetFlowsheetSurfaceHeight
        Return FlowsheetSurface.Size.Height
    End Function

    ''' <summary>
    ''' UI hook for reordering simulation objects in the calculation order. Cross-platform
    ''' hosts (Avalonia / WinForms) assign a delegate that opens the appropriate
    ''' dialog. If nothing is wired up, ChangeCalculationOrder returns the input unchanged.
    ''' This keeps the engine free of a hard-coded System.Windows.Forms.Form reference.
    ''' </summary>
    Public Property CustomCalcOrderEditor As Func(Of List(Of String), List(Of String))


    ''' <summary>
    ''' UI hooks for the system clipboard, which copying and pasting flowsheet objects goes
    ''' through. Each host assigns them at startup; without them the text is kept in this
    ''' process only, so copying between two running instances needs the host to wire them up.
    ''' </summary>
    Public Shared Property ClipboardTextWriter As Action(Of String)
        Get
            Return SharedClasses.SystemClipboard.Writer
        End Get
        Set(value As Action(Of String))
            SharedClasses.SystemClipboard.Writer = value
        End Set
    End Property

    ''' <summary>Reads the clipboard text. See <see cref="ClipboardTextWriter"/>.</summary>
    Public Shared Property ClipboardTextReader As Func(Of String)
        Get
            Return SharedClasses.SystemClipboard.Reader
        End Get
        Set(value As Func(Of String))
            SharedClasses.SystemClipboard.Reader = value
        End Set
    End Property

    Private Shared Sub SetClipboardText(text As String)

        SharedClasses.SystemClipboard.SetText(text)

    End Sub

    Private Shared Function GetClipboardText() As String

        Return SharedClasses.SystemClipboard.GetText()

    End Function

    Public Function ChangeCalculationOrder(objects As List(Of String)) As List(Of String) Implements IFlowsheet.ChangeCalculationOrder

        If CustomCalcOrderEditor IsNot Nothing Then
            Dim result As List(Of String) = objects
            RunCodeOnUIThread(Sub()
                                  Try
                                      result = CustomCalcOrderEditor.Invoke(objects)
                                  Catch
                                      result = objects
                                  End Try
                              End Sub)
            Return result
        End If

        Return objects

    End Function

    Public Function GetSpreadsheetObject() As Object Implements IFlowsheet.GetSpreadsheetObject

        Return GetSpreadsheetObjectFunc?.Invoke()

    End Function
    Public Function GetObject(name As String) As ISimulationObject Implements IFlowsheet.GetObject
        Return GetFlowsheetSimulationObject(name)
    End Function

    Public Function GetCompound(name As String) As ICompoundConstantProperties Implements IFlowsheet.GetCompound
        Dim c As ICompoundConstantProperties = Nothing
        If AvailableCompounds.TryGetValue(name, c) Then Return c
        ' the databases spell some names in another case (ChemSep writes N-butane and P-xylene, CoolProp
        ' n-Butane and p-Xylene) and the flowsheet keeps one of them: a single name that differs only in
        ' case is the same compound
        Dim matches = AvailableCompounds.Keys.Where(Function(k) String.Equals(k, name, StringComparison.OrdinalIgnoreCase)).ToList()
        If matches.Count = 1 Then Return AvailableCompounds(matches(0))
        ' the same compound from two databases (same CAS number): the first one loaded
        If matches.Count > 1 AndAlso matches.Select(Function(k) AvailableCompounds(k).CAS_Number).Distinct().Count() = 1 Then Return AvailableCompounds(matches(0))
        If matches.Count > 1 Then
            Throw New KeyNotFoundException(L10n.T("Compound '{0}' matches {1}; give the name exactly as listed.", name, String.Join(", ", matches)))
        End If
        Throw New KeyNotFoundException(L10n.T("Compound '{0}' isn't in the compound database.", name))
    End Function

    Public Function GetPropertyPackage(name As String) As IPropertyPackage Implements IFlowsheet.GetPropertyPackage
        Return PropertyPackages.Values.Where(Function(x) x.Tag = name).FirstOrDefault
    End Function

    Public Function GetReaction(name As String) As IReaction Implements IFlowsheet.GetReaction
        Return Reactions.Values.Where(Function(x) x.Name = name).FirstOrDefault
    End Function

    Public Function GetReactionSet(name As String) As IReactionSet Implements IFlowsheet.GetReactionSet
        Return ReactionSets.Values.Where(Function(x) x.Name = name).FirstOrDefault
    End Function

    Public Sub AutoLayout() Implements IFlowsheet.AutoLayout
        FlowsheetSurface.AutoArrange()
    End Sub

    Public Sub NaturalLayout() Implements IFlowsheet.NaturalLayout
        FlowsheetSurface.ApplyNaturalLayout(FlowsheetSolver.FlowsheetSolver.GetSolvingList(Me, False)(0), 75)
    End Sub

    Public Sub RefreshInterface() Implements IFlowsheet.RefreshInterface
        UpdateInterface()
    End Sub

    Public Sub SetTranslateTextExternalFunction(act As Func(Of String, String)) Implements IFlowsheet.SetTranslateTextExternalFunction
        _translatefunction = act
    End Sub

    Public Function GetScriptText(name As String) As String Implements IFlowsheet.GetScriptText

        Return Scripts.Values.Where(Function(x) x.Title = name).FirstOrDefault().ScriptText

    End Function

    Public Function GetSimulationFilePath() As String Implements IFlowsheet.GetSimulationFilePath

        Return FlowsheetOptions.FilePath

    End Function

    Public Function GetSimulationFileDirectory() As String Implements IFlowsheet.GetSimulationFileDirectory

        Return Path.GetDirectoryName(FlowsheetOptions.FilePath)

    End Function

    Public Overridable Sub ClearLog() Implements IFlowsheet.ClearLog


    End Sub

    Public MustOverride Property SupressMessages As Boolean Implements IFlowsheet.SupressMessages

    Private Sub IFlowsheet_RunScript(name As String) Implements IFlowsheet.RunScript
        Dim script = Scripts.Where(Function(s) s.Value.Title = name).FirstOrDefault()
        RunScript(script.Key)
    End Sub

    Public Property PythonPreprocessor() As Action(Of String) Implements IFlowsheet.PythonPreprocessor

    Public Property AvailableExternalUnitOperations As Dictionary(Of String, IExternalUnitOperation) Implements IFlowsheet.AvailableExternalUnitOperations
        Get
            Return ExternalUnitOperations
        End Get
        Set(value As Dictionary(Of String, IExternalUnitOperation))
            ExternalUnitOperations = value
        End Set
    End Property

    Public Property AvailableSimulationObjects As Dictionary(Of String, ISimulationObject) Implements IFlowsheet.AvailableSimulationObjects
        Get
            Return ObjectList
        End Get
        Set(value As Dictionary(Of String, ISimulationObject))
            ObjectList = value
        End Set
    End Property

    Public Property Results As IFlowsheetResults = New SharedClasses.DWSIM.Flowsheet.FlowsheetResults() Implements IFlowsheet.Results

    Public Property ParticleSizeDistributions As List(Of ISolidParticleSizeDistribution) = New List(Of ISolidParticleSizeDistribution) Implements IFlowsheet.ParticleSizeDistributions

    Public Property LastSuccessfulSolutionState As String = "" Implements IFlowsheet.LastSuccessfulSolutionState

    Private Shared Function LoadFromExtensionsFolder(ByVal sender As Object, ByVal args As ResolveEventArgs) As Assembly

        ' If an assembly with this name is already loaded, return that one. Loading a second copy
        ' from the extensions folder gives two assemblies of the same identity, and a type from one
        ' cannot be cast to the same type from the other. That is what broke the Plus unit operations
        ' that draw their icon with SkiaSharp: the host passed its SKCanvas to the extension and the
        ' cast failed with "SkiaSharp.SKCanvas cannot be cast to SkiaSharp.SKCanvas".
        Dim requestedName As String = New AssemblyName(args.Name).Name
        For Each loadedAsm As Assembly In AppDomain.CurrentDomain.GetAssemblies()
            If Not loadedAsm.IsDynamic AndAlso String.Equals(loadedAsm.GetName().Name, requestedName, StringComparison.OrdinalIgnoreCase) Then
                Return loadedAsm
            End If
        Next

        Dim directories = New List(Of String)({
                Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location),
                Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "extenders"),
                Directory.GetParent(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)).FullName,
                Path.Combine(Directory.GetParent(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)).FullName, "extenders"),
                Directory.GetCurrentDirectory(),
                Path.Combine(Directory.GetCurrentDirectory(), "extenders")
            })

        For Each Dir1 In directories
            Dim fullPath = Path.Combine(Dir1, New AssemblyName(args.Name).Name + ".dll")
            If (File.Exists(fullPath)) Then
                Dim Assembly1 = Assembly.LoadFrom(fullPath)
                Return Assembly1
            Else
                fullPath = Path.Combine(Dir1, New AssemblyName(args.Name).Name + ".exe")
                If (File.Exists(fullPath)) Then
                    Dim Assembly1 = Assembly.LoadFrom(fullPath)
                    Return Assembly1
                End If
            End If
        Next

    End Function

    Public Sub ToggleFlowsheetAnimation() Implements IFlowsheet.ToggleFlowsheetAnimation
        Throw New NotImplementedException()
    End Sub

    Public Function RunCodeOnUIThread2(act As Action) As Task Implements IFlowsheet.RunCodeOnUIThread2
        Throw New NotImplementedException()
    End Function

    ''' <summary>
    ''' Creates a conversion reaction
    ''' </summary>
    ''' <param name="name">Reaction name</param>
    ''' <param name="description">Reaction description</param>
    ''' <param name="compounds_and_stoichcoeffs">Compound names and their stoichiometric coefficients</param>
    ''' <param name="basecompound">Base compound</param>
    ''' <param name="reactionphase">reaction phase: mixture, vapor, liquid or solid</param>
    ''' <param name="conversionExpression">Conversion expression as a function of temperature (T) (result in %)</param>
    ''' <returns>IReaction object</returns>
    Public Function CreateConversionReaction(name As String, description As String, compounds_and_stoichcoeffs As Dictionary(Of String, Double),
                                             basecompound As String, reactionphase As String, conversionExpression As String) As IReaction Implements IFlowsheet.CreateConversionReaction

        Dim r As New Reaction()
        r.ReactionType = ReactionType.Conversion
        r.ID = name
        r.Name = name
        r.Description = description
        For Each kvp In compounds_and_stoichcoeffs
            r.Components.Add(kvp.Key, New ReactionStoichBase(kvp.Key, kvp.Value, False, 0, 0))
        Next
        r.Components(basecompound).IsBaseReactant = True
        r.BaseReactant = basecompound
        CalcReactionStoichiometry(r)
        Select Case reactionphase.ToLower()
            Case "mixture"
                r.ReactionPhase = PhaseName.Mixture
            Case "vapor"
                r.ReactionPhase = PhaseName.Vapor
            Case "liquid"
                r.ReactionPhase = PhaseName.Liquid
            Case "solid"
                r.ReactionPhase = PhaseName.Solid
        End Select
        r.Expression = conversionExpression

        Return r

    End Function

    ''' <summary>
    ''' Creates an equilibrium reaction
    ''' </summary>
    ''' <param name="name">Reaction name</param>
    ''' <param name="description">Reaction description</param>
    ''' <param name="compounds_and_stoichcoeffs">Compound names and their stoichiometric coefficients</param>
    ''' <param name="basecompound">Base compound</param>
    ''' <param name="basis">Reaction basis: activity, fugacity, partial pressure, molar concentration, mass concentration, molar fraction or mass fraction</param>
    ''' <param name="units">basis units</param>
    ''' <param name="Tapproach">temperature approach in K</param>
    ''' <param name="lnKeq_fT"></param>
    ''' <returns>IReaction object</returns>
    Public Function CreateEquilibriumReaction(name As String, description As String, compounds_and_stoichcoeffs As Dictionary(Of String, Double),
                                              basecompound As String, reactionphase As String, basis As String, units As String, Tapproach As Double,
                                              lnKeq_fT As String) As IReaction Implements IFlowsheet.CreateEquilibriumReaction

        Dim r As New Reaction()
        r.ReactionType = ReactionType.Equilibrium
        r.ID = name
        r.Name = name
        r.Description = description
        For Each kvp In compounds_and_stoichcoeffs
            r.Components.Add(kvp.Key, New ReactionStoichBase(kvp.Key, kvp.Value, False, 0, 0))
        Next
        r.Components(basecompound).IsBaseReactant = True
        r.BaseReactant = basecompound
        CalcReactionStoichiometry(r)
        Select Case reactionphase.ToLower()
            Case "mixture"
                r.ReactionPhase = PhaseName.Mixture
            Case "vapor"
                r.ReactionPhase = PhaseName.Vapor
            Case "liquid"
                r.ReactionPhase = PhaseName.Liquid
            Case "solid"
                r.ReactionPhase = PhaseName.Solid
        End Select
        Select Case basis.ToLower()
            Case "activity"
                r.ReactionBasis = ReactionBasis.Activity
            Case "fugacity"
                r.ReactionBasis = ReactionBasis.Fugacity
            Case "molar concentration"
                r.ReactionBasis = ReactionBasis.MolarConc
            Case "mass concentration"
                r.ReactionBasis = ReactionBasis.MassConc
            Case "molar fraction"
                r.ReactionBasis = ReactionBasis.MolarFrac
            Case "mass fraction"
                r.ReactionBasis = ReactionBasis.MassFrac
            Case "partial pressure"
                r.ReactionBasis = ReactionBasis.PartialPress
        End Select
        r.EquilibriumReactionBasisUnits = units
        r.Approach = Tapproach
        If lnKeq_fT <> "" Then r.KExprType = KOpt.Expression Else r.KExprType = KOpt.Gibbs
        r.Expression = lnKeq_fT

        Return r

    End Function

    ''' <summary>
    ''' creates a kinetic reaction
    ''' </summary>
    ''' <param name="name">Reaction name</param>
    ''' <param name="description">reaction description</param>
    ''' <param name="compounds_and_stoichcoeffs">Compounds and stoichiometric coefficients</param>
    ''' <param name="directorders">direct order coefficients</param>
    ''' <param name="reverseorders">reverse order coefficients</param>
    ''' <param name="basecompound">base compound</param>
    ''' <param name="reactionphase">reaction phase: mixture, vapor, liquid or solid</param>
    ''' <param name="basis">Reaction basis: activity, fugacity, partial pressure, molar concentration, mass concentration, molar fraction or mass fraction</param>
    ''' <param name="amountunits">amount units</param>
    ''' <param name="rateunits">rate units</param>
    ''' <param name="Aforward">forward reaction A parameter</param>
    ''' <param name="Eforward">forward reaction E parameter</param>
    ''' <param name="Areverse">reverse reaction A parameter</param>
    ''' <param name="Ereverse">reverse reaction E parameter</param>
    ''' <param name="Expr_forward"></param>
    ''' <param name="Expr_reverse"></param>
    ''' <returns>IReaction object</returns>
    Public Function CreateKineticReaction(name As String, description As String, compounds_and_stoichcoeffs As Dictionary(Of String, Double),
                                          directorders As Dictionary(Of String, Double), reverseorders As Dictionary(Of String, Double),
                                          basecompound As String, reactionphase As String, basis As String, amountunits As String,
                                          rateunits As String, Aforward As Double, Eforward As Double, Areverse As Double, Ereverse As Double,
                                          Expr_forward As String, Expr_reverse As String) As IReaction Implements IFlowsheet.CreateKineticReaction

        Dim r As New Reaction()
        r.ReactionType = ReactionType.Kinetic
        r.ID = name
        r.Name = name
        r.Description = description
        For Each kvp In compounds_and_stoichcoeffs
            r.Components.Add(kvp.Key, New ReactionStoichBase(kvp.Key, kvp.Value, False, directorders(kvp.Key), reverseorders(kvp.Key)))
        Next
        r.Components(basecompound).IsBaseReactant = True
        r.BaseReactant = basecompound
        CalcReactionStoichiometry(r)
        Select Case reactionphase.ToLower()
            Case "mixture"
                r.ReactionPhase = PhaseName.Mixture
            Case "vapor"
                r.ReactionPhase = PhaseName.Vapor
            Case "liquid"
                r.ReactionPhase = PhaseName.Liquid
            Case "solid"
                r.ReactionPhase = PhaseName.Solid
        End Select
        Select Case basis.ToLower()
            Case "activity"
                r.ReactionBasis = ReactionBasis.Activity
            Case "fugacity"
                r.ReactionBasis = ReactionBasis.Fugacity
            Case "molar concentration"
                r.ReactionBasis = ReactionBasis.MolarConc
            Case "mass concentration"
                r.ReactionBasis = ReactionBasis.MassConc
            Case "molar fraction"
                r.ReactionBasis = ReactionBasis.MolarFrac
            Case "mass fraction"
                r.ReactionBasis = ReactionBasis.MassFrac
            Case "partial pressure"
                r.ReactionBasis = ReactionBasis.PartialPress
        End Select
        r.VelUnit = rateunits
        r.ConcUnit = amountunits
        r.A_Forward = Aforward
        r.E_Forward = Eforward
        r.A_Reverse = Areverse
        r.E_Reverse = Ereverse
        If Expr_forward <> "" Then
            r.ReactionKinFwdType = ReactionKineticType.UserDefined
            r.ReactionKinFwdExpression = Expr_forward
        Else
            r.ReactionKinFwdType = ReactionKineticType.Arrhenius
        End If
        If Expr_reverse <> "" Then
            r.ReactionKinRevType = ReactionKineticType.UserDefined
            r.ReactionKinRevExpression = Expr_reverse
        Else
            r.ReactionKinRevType = ReactionKineticType.Arrhenius
        End If

        Return r

    End Function

    ''' <summary>
    ''' creates a heterogeneous catalytic reaction
    ''' </summary>
    ''' <param name="name">Reaction name</param>
    ''' <param name="description">reaction description</param>
    ''' <param name="compounds_and_stoichcoeffs">Compounds and stoichiometric coefficients</param>
    ''' <param name="basecompound">base compound</param>
    ''' <param name="reactionphase">reaction phase: mixture, vapor, liquid or solid</param>
    ''' <param name="basis">Reaction basis: activity, fugacity, partial pressure, molar concentration, mass concentration, molar fraction or mass fraction</param>
    ''' <param name="amountunits">amount units</param>
    ''' <param name="rateunits">rate units</param>
    ''' <param name="numeratorExpression">numerator expression</param>
    ''' <param name="denominatorExpression">denominator expression</param>
    ''' <returns>IReaction object</returns>
    Public Function CreateHetCatReaction(name As String, description As String, compounds_and_stoichcoeffs As Dictionary(Of String, Double),
                                         basecompound As String, reactionphase As String, basis As String, amountunits As String,
                                         rateunits As String, numeratorExpression As String, denominatorExpression As String) As IReaction Implements IFlowsheet.CreateHetCatReaction

        Dim r As New Reaction()
        r.ReactionType = ReactionType.Heterogeneous_Catalytic
        r.ID = name
        r.Name = name
        r.Description = description
        For Each kvp In compounds_and_stoichcoeffs
            r.Components.Add(kvp.Key, New ReactionStoichBase(kvp.Key, kvp.Value, False, 0, 0))
        Next
        r.Components(basecompound).IsBaseReactant = True
        r.BaseReactant = basecompound
        CalcReactionStoichiometry(r)
        Select Case reactionphase.ToLower()
            Case "mixture"
                r.ReactionPhase = PhaseName.Mixture
            Case "vapor"
                r.ReactionPhase = PhaseName.Vapor
            Case "liquid"
                r.ReactionPhase = PhaseName.Liquid
            Case "solid"
                r.ReactionPhase = PhaseName.Solid
        End Select
        Select Case basis.ToLower()
            Case "activity"
                r.ReactionBasis = ReactionBasis.Activity
            Case "fugacity"
                r.ReactionBasis = ReactionBasis.Fugacity
            Case "molar concentration"
                r.ReactionBasis = ReactionBasis.MolarConc
            Case "mass concentration"
                r.ReactionBasis = ReactionBasis.MassConc
            Case "molar fraction"
                r.ReactionBasis = ReactionBasis.MolarFrac
            Case "mass fraction"
                r.ReactionBasis = ReactionBasis.MassFrac
            Case "partial pressure"
                r.ReactionBasis = ReactionBasis.PartialPress
        End Select
        r.VelUnit = rateunits
        r.ConcUnit = amountunits
        r.RateEquationNumerator = numeratorExpression
        r.RateEquationDenominator = denominatorExpression

        Return r

    End Function

    Public Function CreateReactionSet(name As String, description As String) As IReactionSet Implements IFlowsheet.CreateReactionSet

        Dim rs As New ReactionSet(name, name, description)
        Return rs

    End Function

    Public Sub AddReaction(reaction As IReaction) Implements IFlowsheet.AddReaction

        Reactions.Add(reaction.ID, reaction)

    End Sub

    Public Sub AddReactionSet(reactionSet As IReactionSet) Implements IFlowsheet.AddReactionSet

        ReactionSets.Add(reactionSet.ID, reactionSet)

    End Sub

    Public Sub AddReactionToSet(reactionID As String, reactionSetID As String, enabled As Boolean, rank As Integer) Implements IFlowsheet.AddReactionToSet

        ReactionSets(reactionSetID).Reactions.Add(reactionID, New ReactionSetBase(reactionID, rank, enabled))

    End Sub

    Public Function GetAvailablePropertyPackages() As List(Of String) Implements IFlowsheet.GetAvailablePropertyPackages

        Return AvailablePropertyPackages.Keys.ToList()

    End Function

    Public Function CreatePropertyPackage(name As String) As IPropertyPackage Implements IFlowsheet.CreatePropertyPackage

        Dim pp = AvailablePropertyPackages(name).Clone()
        pp.Tag = pp.ComponentName
        Return pp

    End Function

    Public Function CreateAndAddPropertyPackage(name As String) As IPropertyPackage Implements IFlowsheet.CreateAndAddPropertyPackage

        Dim pp = AvailablePropertyPackages(name).Clone()
        pp.Tag = pp.ComponentName
        AddPropertyPackage(pp)
        Return pp

    End Function

    Public Function AddCompound(compname As String) As ICompoundConstantProperties Implements IFlowsheet.AddCompound

        Dim c = GetCompound(compname)
        ' a compound already in the flowsheet (the name may differ in case) stays as it is
        If Options.SelectedComponents.ContainsKey(c.Name) Then Return Options.SelectedComponents(c.Name)
        Options.SelectedComponents.Add(c.Name, c)
        If Options.NotSelectedComponents.ContainsKey(c.Name) Then Options.NotSelectedComponents.Remove(c.Name)
        Return c

    End Function

    Private Sub CalcReactionStoichiometry(rc As IReaction)

        Dim hp, hr, bp, br, brsc, gp, gr As Double

        Dim eq As String = ""
        'build reaction equation
        'scan for reactants
        For Each c In rc.Components
            If Not Options.SelectedComponents.ContainsKey(c.Key) Then Continue For
            Dim comp = Options.SelectedComponents(c.Key)
            If c.Value.StoichCoeff < 0 Then
                If c.Value.StoichCoeff = -1 Then
                    eq += comp.Formula & " + "
                Else
                    eq += Math.Abs(c.Value.StoichCoeff) & comp.Formula & " + "
                End If
                hr += Math.Abs(c.Value.StoichCoeff) * comp.IG_Enthalpy_of_Formation_25C * comp.Molar_Weight
                br += Math.Abs(c.Value.StoichCoeff) * comp.Molar_Weight
                gr += Math.Abs(c.Value.StoichCoeff) * comp.IG_Gibbs_Energy_of_Formation_25C * comp.Molar_Weight
            End If
        Next
        If eq.Length >= 2 Then eq = eq.Remove(eq.Length - 2, 2)
        eq += "<--> "
        'scan for products
        For Each c In rc.Components
            If Not Options.SelectedComponents.ContainsKey(c.Key) Then Continue For
            Dim comp = Options.SelectedComponents(c.Key)
            If c.Value.StoichCoeff > 0 Then
                If c.Value.StoichCoeff = 1 Then
                    eq += comp.Formula & " + "
                Else
                    eq += Math.Abs(c.Value.StoichCoeff) & comp.Formula & " + "
                End If
                hp += Math.Abs(c.Value.StoichCoeff) * comp.IG_Enthalpy_of_Formation_25C * comp.Molar_Weight
                bp += Math.Abs(c.Value.StoichCoeff) * comp.Molar_Weight
                gp += Math.Abs(c.Value.StoichCoeff) * comp.IG_Gibbs_Energy_of_Formation_25C * comp.Molar_Weight
            End If
        Next
        eq = eq.Remove(eq.Length - 2, 2)

        brsc = Math.Abs(rc.Components.Where(Function(c) c.Value.IsBaseReactant).FirstOrDefault().Value.StoichCoeff)

        rc.ReactionHeat = (hp - hr) / brsc
        rc.ReactionGibbsEnergy = (gp - gr) / brsc

        rc.StoichBalance = bp - br
        rc.Equation = eq

    End Sub

    Public Sub SetDirtyStatus() Implements IFlowsheet.SetDirtyStatus

        For Each obj In SimulationObjects.Values
            obj.SetDirtyStatus(True)
        Next

    End Sub

    Public Sub DisplayBrowserWindow(url As String) Implements IFlowsheet.DisplayBrowserWindow
        Throw New NotImplementedException()
    End Sub

    Public Sub DisplayDockableBrowserWindow(url As String) Implements IFlowsheet.DisplayDockableBrowserWindow
        Throw New NotImplementedException()
    End Sub

    Public Sub ReleaseResources() Implements IFlowsheet.ReleaseResources

        Me.ProcessScripts(Enums.Scripts.EventType.SimulationClosed, Enums.Scripts.ObjectType.Simulation, "")

        'dispose objects

        Try
            FileDatabaseProvider.ReleaseDatabase()
        Catch ex As Exception
        End Try

        For Each obj As MaterialStream In SimulationObjects.Values.Where(Function(so) TypeOf so Is MaterialStream)
            For Each p In obj.Phases.Values
                p.Compounds.Clear()
            Next
            obj.Dispose()
            obj.SetFlowsheet(Nothing)
        Next

        'For Each uobj As SharedClasses.UnitOperations.BaseClass In SimulationObjects.Values
        '    uobj.GraphicObject = Nothing
        '    Try
        '        If uobj.disposedValue = False Then
        '            uobj.Dispose()
        '            uobj = Nothing
        '        End If
        '    Catch ex As Exception
        '    End Try
        'Next

        'For Each gobj In GraphicObjects.Values
        '    gobj.Owner = Nothing
        'Next

        FlowsheetSurface = Nothing
        FileDatabaseProvider = Nothing

        GraphicObjects.Clear()
        SimulationObjects.Clear()
        OptimizationCollection.Clear()
        SensAnalysisCollection.Clear()
        PropertyPackages.Clear()
        SelectedCompounds.Clear()
        Options.SelectedComponents = Nothing
        Options.NotSelectedComponents = Nothing
        Options.SelectedUnitSystem = Nothing
        Options.SelectedUnitSystem1 = Nothing
        Options = Nothing

    End Sub

#Region "    Snapshots"

    'above zero while an operation that registered its own snapshot runs the steps that would register more
    Private _snapshotSuspendCount As Integer = 0

    Public Sub RegisterSnapshot(stype As SnapshotType, Optional obj As ISimulationObject = Nothing) Implements IFlowsheet.RegisterSnapshot

        If Options.EnabledUndoRedo AndAlso _snapshotSuspendCount = 0 Then

            Dim sdata = GetSnapshot(stype, obj)
            UndoStack.Push(New Tuple(Of SnapshotType, XDocument)(stype, sdata))
            RedoStack.Clear()

        End If

    End Sub

    Public Function GetSnapshot(stype As SnapshotType, Optional obj As ISimulationObject = Nothing) As XDocument Implements IFlowsheet.GetSnapshot

        Dim xdoc As New XDocument()
        Dim xel As XElement

        Dim ci As CultureInfo = CultureInfo.InvariantCulture

        Dim IncludeObjectData, IncludeObjectLayout, RestoreObjects, IncludeCompounds, IncludeReactionSubsystem, IncludePropertyPackages,
            IncludeSpreadsheet, IncludeSimulationSettings, IncludeWindowLayout As Boolean

        Select Case stype
            Case SnapshotType.All
                IncludeCompounds = True
                IncludeObjectData = True
                IncludeObjectLayout = True
                IncludePropertyPackages = True
                IncludeReactionSubsystem = True
                IncludeSimulationSettings = True
                IncludeSpreadsheet = True
                IncludeWindowLayout = True
                RestoreObjects = True
            Case SnapshotType.Compounds
                IncludeCompounds = True
            Case SnapshotType.ObjectAddedOrRemoved
                RestoreObjects = True
            Case SnapshotType.ObjectData
                IncludeObjectData = True
            Case SnapshotType.ObjectLayout
                IncludeObjectLayout = True
            Case SnapshotType.PropertyPackages
                IncludePropertyPackages = True
            Case SnapshotType.ReactionSubsystem
                IncludeReactionSubsystem = True
            Case SnapshotType.SimulationSettings
                IncludeSimulationSettings = True
            Case SnapshotType.Spreadsheet
                IncludeSpreadsheet = True
            Case SnapshotType.WindowLayout
                IncludeWindowLayout = True
        End Select

        xdoc.Add(New XElement("DWSIM_Simulation_Data"))

        If IncludeObjectData Or IncludeObjectLayout Then

            If IncludeObjectData Then

                xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("SimulationObjects"))
                xel = xdoc.Element("DWSIM_Simulation_Data").Element("SimulationObjects")

                If obj Is Nothing Then

                    For Each obj In SimulationObjects.Values
                        obj.SetFlowsheet(Me)
                        xel.Add(New XElement("SimulationObject", {obj.SaveData().ToArray()}))
                    Next

                Else

                    SimulationObjects(obj.Name).SetFlowsheet(Me)
                    xel.Add(New XElement("SimulationObject", {SimulationObjects(obj.Name).SaveData().ToArray()}))

                End If

            Else 'includeobjectlayout

                xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("GraphicObjects"))
                xel = xdoc.Element("DWSIM_Simulation_Data").Element("GraphicObjects")

                For Each go As GraphicObject In GraphicObjects.Values
                    If Not go.IsConnector And Not go.ObjectType = ObjectType.GO_FloatingTable Then xel.Add(New XElement("GraphicObject", go.SaveData().ToArray()))
                Next

            End If

        Else

            xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("Settings"))
            xel = xdoc.Element("DWSIM_Simulation_Data").Element("Settings")
            xel.Add(Options.SaveData().ToArray())

            xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("DynamicProperties"))
            xel = xdoc.Element("DWSIM_Simulation_Data").Element("DynamicProperties")

            Dim extraprops = DirectCast(ExtraProperties, IDictionary(Of String, Object))
            For Each item In extraprops
                Try
                    xel.Add(New XElement("Property", {New XElement("Name", item.Key),
                                                                           New XElement("PropertyType", item.Value.GetType.ToString),
                                                                           New XElement("Data", Newtonsoft.Json.JsonConvert.SerializeObject(item.Value))}))
                Catch ex As Exception
                End Try
            Next

            If RestoreObjects Then

                xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("GraphicObjects"))
                xel = xdoc.Element("DWSIM_Simulation_Data").Element("GraphicObjects")

                For Each go As GraphicObject In GraphicObjects.Values
                    If Not go.IsConnector And Not go.ObjectType = ObjectType.GO_FloatingTable Then xel.Add(New XElement("GraphicObject", go.SaveData().ToArray()))
                Next

                xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("SimulationObjects"))
                xel = xdoc.Element("DWSIM_Simulation_Data").Element("SimulationObjects")

                For Each so As SharedClasses.UnitOperations.BaseClass In SimulationObjects.Values
                    so.SetFlowsheet(Me)
                    xel.Add(New XElement("SimulationObject", {so.SaveData().ToArray()}))
                Next

                xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("DynamicsManager"))
                xel = xdoc.Element("DWSIM_Simulation_Data").Element("DynamicsManager")

                xel.Add(DirectCast(DynamicsManager, ICustomXMLSerialization).SaveData().ToArray())

                xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("ScriptItems"))
                xel = xdoc.Element("DWSIM_Simulation_Data").Element("ScriptItems")

                For Each scr As Script In Scripts.Values
                    xel.Add(New XElement("ScriptItem", scr.SaveData().ToArray()))
                Next

                xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("ChartItems"))
                xel = xdoc.Element("DWSIM_Simulation_Data").Element("ChartItems")

                For Each ch As SharedClasses.Charts.Chart In Charts.Values
                    xel.Add(New XElement("ChartItem", ch.SaveData().ToArray()))
                Next

            End If

            If IncludePropertyPackages Then

                xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("PropertyPackages"))
                xel = xdoc.Element("DWSIM_Simulation_Data").Element("PropertyPackages")

                For Each pp In Options.PropertyPackages
                    Dim createdms As Boolean = False
                    If pp.Value.CurrentMaterialStream Is Nothing Then
                        Dim ms As New Streams.MaterialStream("", "", Me, pp.Value)
                        AddCompoundsToMaterialStream(ms)
                        pp.Value.CurrentMaterialStream = ms
                        createdms = True
                    End If
                    xel.Add(New XElement("PropertyPackage", {New XElement("ID", pp.Key),
                                                             DirectCast(pp.Value, Interfaces.ICustomXMLSerialization).SaveData().ToArray()}))
                    If createdms Then pp.Value.CurrentMaterialStream = Nothing
                Next

            End If

            If IncludeCompounds Then

                xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("Compounds"))
                xel = xdoc.Element("DWSIM_Simulation_Data").Element("Compounds")

                For Each cp As ConstantProperties In Options.SelectedComponents.Values
                    xel.Add(New XElement("Compound", cp.SaveData().ToArray()))
                Next

            End If

            If IncludeReactionSubsystem Then

                xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("ReactionSets"))
                xel = xdoc.Element("DWSIM_Simulation_Data").Element("ReactionSets")

                For Each pp As KeyValuePair(Of String, Interfaces.IReactionSet) In Options.ReactionSets
                    xel.Add(New XElement("ReactionSet", DirectCast(pp.Value, Interfaces.ICustomXMLSerialization).SaveData().ToArray()))
                Next

                xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("Reactions"))
                xel = xdoc.Element("DWSIM_Simulation_Data").Element("Reactions")

                For Each pp As KeyValuePair(Of String, Interfaces.IReaction) In Options.Reactions
                    xel.Add(New XElement("Reaction", {DirectCast(pp.Value, Interfaces.ICustomXMLSerialization).SaveData().ToArray()}))
                Next

            End If

            xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("MessagesLog"))
            xel = xdoc.Element("DWSIM_Simulation_Data").Element("MessagesLog")

            Dim inner_elements As New List(Of XElement)
            For Each item In MessagesLog
                inner_elements.Add(New XElement("Message", item))
            Next
            xel.Add(inner_elements)

            xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("Results"))
            xel = xdoc.Element("DWSIM_Simulation_Data").Element("Results")
            xel.Add(DirectCast(Results, ICustomXMLSerialization).SaveData().ToArray())

        End If

        Return xdoc

    End Function

    Public Sub RestoreSnapshot(xdata As XDocument, stype As SnapshotType) Implements IFlowsheet.RestoreSnapshot

        Dim ci As CultureInfo = CultureInfo.InvariantCulture

        Dim excs As New Concurrent.ConcurrentBag(Of Exception)

        Dim xdoc As XDocument = xdata

        Dim data As List(Of XElement) = Nothing

        Select Case stype

            Case SnapshotType.ObjectData, SnapshotType.ObjectLayout

                If stype = SnapshotType.ObjectData Then

                    If xdoc.Element("DWSIM_Simulation_Data").Element("SimulationObjects") IsNot Nothing Then

                        data = xdoc.Element("DWSIM_Simulation_Data").Element("SimulationObjects").Elements.ToList

                        For Each xel In data
                            Dim id As String = xel.<Name>.Value
                            Dim obj As ISimulationObject = SimulationObjects(id)
                            obj.LoadData(xel.Elements.ToList)
                            obj.GraphicObject = GraphicObjects(id)
                            obj.SetFlowsheet(Me)
                            If TypeOf obj Is Streams.MaterialStream Then
                                For Each phase As BaseClasses.Phase In DirectCast(obj, Streams.MaterialStream).Phases.Values
                                    For Each c As ConstantProperties In Options.SelectedComponents.Values
                                        phase.Compounds(c.Name).ConstantProperties = c
                                    Next
                                Next
                            ElseIf TypeOf obj Is CapeOpenUO Then
                                If DirectCast(obj, CapeOpenUO)._seluo.Name.ToLower.Contains("chemsep") Then
                                    DirectCast(obj.GraphicObject, Shapes.CAPEOPENGraphic).ChemSep = True
                                    If obj.GraphicObject.Height = 40 And obj.GraphicObject.Width = 40 Then
                                        obj.GraphicObject.Width = 144
                                        obj.GraphicObject.Height = 180
                                    End If
                                End If
                            ElseIf TypeOf obj Is Input Then
                                GraphicObjectControlPanelModeEditors.SetInputDelegate(obj.GraphicObject, obj)
                            ElseIf TypeOf obj Is PIDController Then
                                GraphicObjectControlPanelModeEditors.SetPIDDelegate(obj.GraphicObject, obj)
                            End If
                        Next

                        ResetCalculationStatus()

                    End If

                Else

                    If xdoc.Element("DWSIM_Simulation_Data").Element("GraphicObjects") IsNot Nothing Then

                        data = xdoc.Element("DWSIM_Simulation_Data").Element("GraphicObjects").Elements.ToList

                        'graphic objects

                        For Each xel As XElement In data
                            Dim id As String = xel.<Name>.Value
                            Dim obj As GraphicObject = GraphicObjects(id)
                            obj.LoadData(xel.Elements.ToList)
                            If SimulationObjects.ContainsKey(id) Then
                                obj.Owner = SimulationObjects(id)
                            End If
                            obj.Flowsheet = Me
                        Next

                    End If

                End If

            Case Else

                If xdoc.Element("DWSIM_Simulation_Data").Element("Results") IsNot Nothing Then

                    Results = New SharedClasses.DWSIM.Flowsheet.FlowsheetResults

                    data = xdoc.Element("DWSIM_Simulation_Data").Element("Results").Elements.ToList

                    DirectCast(Results, ICustomXMLSerialization).LoadData(data)

                End If

                If xdoc.Element("DWSIM_Simulation_Data").Element("Settings") IsNot Nothing Then

                    data = xdoc.Element("DWSIM_Simulation_Data").Element("Settings").Elements.ToList

                    Try
                        Options.LoadData(data)
                        Options.EnabledUndoRedo = False
                    Catch ex As Exception
                        excs.Add(New Exception(L10n.T("Error Loading Flowsheet Settings"), ex))
                    End Try

                End If

                If xdoc.Element("DWSIM_Simulation_Data").Element("GraphicObjects") IsNot Nothing Then

                    data = xdoc.Element("DWSIM_Simulation_Data").Element("GraphicObjects").Elements.ToList

                    'graphic objects

                    'the surface draws its own list, so it is rebuilt together with the dictionary: otherwise a restored
                    'object isn't drawn and the connectors of the replaced objects stay on the canvas as orphan lines
                    GraphicObjects.Clear()
                    FlowsheetSurface.DrawingObjects.Clear()

                    For Each xel As XElement In data
                        Try
                            ' An empty <GraphicObject/> carries nothing to read. Files written by older versions contain
                            ' one - the FOSSEE flowsheets do - and dereferencing its missing children failed the load of
                            ' the whole flowsheet: four NullReferenceExceptions, none of them about a real object.
                            If xel.Element("Type") Is Nothing OrElse xel.Element("ObjectType") Is Nothing Then Continue For
                            xel.Element("Type").Value = xel.Element("Type").Value.Replace("Microsoft.MSDN.Samples.GraphicObjects", "DWSIM.DrawingTools.GraphicObjects")
                            xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("OT_Ajuste", "OT_Adjust")
                            xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("OT_Especificacao", "OT_Spec")
                            xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("OT_Reciclo", "OT_Recycle")
                            xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("GO_Texto", "GO_Text")
                            xel.Element("ObjectType").Value = xel.Element("ObjectType").Value.Replace("GO_Figura", "GO_Image")
                            Dim obj As GraphicObject = Nothing
                            Dim t As Type = Type.GetType(xel.Element("Type").Value, False)
                            If Not t Is Nothing Then obj = Activator.CreateInstance(t)
                            If obj Is Nothing Then
                                If xel.Element("Type").Value.Contains("OxyPlotGraphic") Then
                                    obj = CType(Drawing.SkiaSharp.Extended.Shared.ReturnInstance(xel.Element("Type").Value.Replace("Shapes", "Charts")), GraphicObject)
                                Else
                                    obj = CType(GraphicObject.ReturnInstance(xel.Element("Type").Value), GraphicObject)
                                End If
                            End If
                            If Not obj Is Nothing Then
                                obj.LoadData(xel.Elements.ToList)
                                If TypeOf obj Is TableGraphic Then
                                    DirectCast(obj, TableGraphic).Flowsheet = Me
                                ElseIf TypeOf obj Is MasterTableGraphic Then
                                    DirectCast(obj, MasterTableGraphic).Flowsheet = Me
                                ElseIf TypeOf obj Is SpreadsheetTableGraphic Then
                                    DirectCast(obj, SpreadsheetTableGraphic).Flowsheet = Me
                                ElseIf TypeOf obj Is Charts.OxyPlotGraphic Then
                                    DirectCast(obj, Charts.OxyPlotGraphic).Flowsheet = Me
                                ElseIf TypeOf obj Is Shapes.RigorousColumnGraphic Or TypeOf obj Is Shapes.AbsorptionColumnGraphic Or TypeOf obj Is Shapes.CAPEOPENGraphic Then
                                    obj.CreateConnectors(xel.Element("InputConnectors").Elements.Count, xel.Element("OutputConnectors").Elements.Count)
                                    obj.PositionConnectors()
                                ElseIf TypeOf obj Is Shapes.ExternalUnitOperationGraphic Then
                                    Dim euo = SharedClasses.Utility.FindExternalUnitOperation(AvailableExternalUnitOperations.Values, obj.Description)
                                    If euo IsNot Nothing Then
                                        obj.Owner = euo
                                        DirectCast(euo, Interfaces.ISimulationObject).GraphicObject = obj
                                        obj.CreateConnectors(0, 0)
                                        obj.Owner = Nothing
                                        DirectCast(euo, Interfaces.ISimulationObject).GraphicObject = Nothing
                                    End If
                                Else
                                    If obj.Name = "" Then obj.Name = obj.Tag
                                    obj.CreateConnectors(0, 0)
                                End If
                                obj.Flowsheet = Me
                                GraphicObjects.Add(obj.Name, obj)
                                FlowsheetSurface.DrawingObjects.Add(obj)
                            End If
                        Catch ex As Exception
                            excs.Add(New Exception(L10n.T("Error Loading Flowsheet Graphic Objects"), ex))
                        End Try
                    Next

                    ' the inlet ports carry "objID|index" in ConnectorName while the outlets reconnect; their names come back afterwards
                    Dim portNames As New Dictionary(Of Global.DWSIM.Interfaces.IConnectionPoint, String)
                    For Each xel As XElement In data
                        Try
                            Dim id As String = xel.Element("Name").Value
                            If id <> "" Then
                                Dim obj As GraphicObject = (From go As GraphicObject In GraphicObjects.Values Where go.Name = id).SingleOrDefault
                                If obj Is Nothing Then obj = (From go As GraphicObject In GraphicObjects.Values Where go.Name = xel.Element("Name").Value).SingleOrDefault
                                If obj IsNot Nothing Then
                                    If xel.Element("InputConnectors") IsNot Nothing Then
                                        Dim i As Integer = 0
                                        For Each xel2 As XElement In xel.Element("InputConnectors").Elements
                                            If xel2.@IsAttached = True Then
                                                If Not portNames.ContainsKey(obj.InputConnectors(i)) Then portNames(obj.InputConnectors(i)) = obj.InputConnectors(i).ConnectorName
                                                obj.InputConnectors(i).ConnectorName = xel2.@AttachedFromObjID & "|" & xel2.@AttachedFromConnIndex
                                                obj.InputConnectors(i).Type = [Enum].Parse(obj.InputConnectors(i).Type.GetType, xel2.@ConnType)
                                            End If
                                            i += 1
                                        Next
                                    End If
                                End If
                            End If
                        Catch ex As Exception
                            excs.Add(New Exception(L10n.T("Error Loading Flowsheet Object Connection Information"), ex))
                        End Try
                    Next

                    For Each xel As XElement In data
                        Try
                            Dim id As String = xel.Element("Name").Value
                            If id <> "" Then
                                Dim obj As GraphicObject = (From go As GraphicObject In GraphicObjects.Values Where go.Name = id).SingleOrDefault
                                If obj IsNot Nothing Then
                                    If xel.Element("OutputConnectors") IsNot Nothing Then
                                        For Each xel2 As XElement In xel.Element("OutputConnectors").Elements
                                            If xel2.@IsAttached = True Then
                                                Dim objToID = xel2.@AttachedToObjID
                                                If objToID <> "" Then
                                                    Dim objTo As GraphicObject = (From go As GraphicObject In GraphicObjects.Values Where go.Name = objToID).SingleOrDefault
                                                    If objTo Is Nothing Then
                                                        objTo = (From go As GraphicObject In GraphicObjects.Values Where go.Name = xel2.@AttachedToObjID).SingleOrDefault
                                                    End If
                                                    Dim fromidx As Integer = -1
                                                    Dim cp As ConnectionPoint = (From cp2 As ConnectionPoint In objTo.InputConnectors Select cp2 Where cp2.ConnectorName.Split("|")(0) = obj.Name).SingleOrDefault
                                                    If cp Is Nothing Then
                                                        cp = (From cp2 As ConnectionPoint In objTo.InputConnectors Select cp2 Where cp2.ConnectorName.Split("|")(0) = xel2.@AttachedToObjID).SingleOrDefault
                                                    End If
                                                    If Not cp Is Nothing Then
                                                        fromidx = cp.ConnectorName.Split("|")(1)
                                                    End If
                                                    If Not obj Is Nothing And Not objTo Is Nothing Then
                                                        ConnectObject(obj, objTo, fromidx, xel2.@AttachedToConnIndex)
                                                    End If
                                                End If
                                            End If
                                        Next
                                    End If
                                    If xel.Element("EnergyConnector") IsNot Nothing Then
                                        For Each xel2 As XElement In xel.Element("EnergyConnector").Elements
                                            If xel2.@IsAttached = True Then
                                                Dim objToID = xel2.@AttachedToObjID
                                                If objToID <> "" Then
                                                    Dim objTo As GraphicObject = (From go As GraphicObject In
                                                                                                GraphicObjects.Values Where go.Name = objToID).SingleOrDefault
                                                    If objTo Is Nothing Then
                                                        obj = (From go As GraphicObject In GraphicObjects.Values Where go.Name = xel2.@AttachedToObjID).SingleOrDefault
                                                    End If
                                                    If Not obj Is Nothing And Not objTo Is Nothing Then
                                                        RestoreEnergyConnectorLink(obj, objTo, Sub() ConnectObject(obj, objTo, -1, xel2.@AttachedToConnIndex))
                                                    End If
                                                End If
                                            End If
                                        Next
                                    End If
                                End If
                            End If
                        Catch ex As Exception
                            excs.Add(New Exception(L10n.T("Error Loading Flowsheet Object Connection Information"), ex))
                        End Try
                    Next
                    For Each kv In portNames
                        kv.Key.ConnectorName = kv.Value
                    Next

                    For Each obj In GraphicObjects.Values
                        If obj.ObjectType = ObjectType.GO_SpreadsheetTable Then
                            DirectCast(obj, SpreadsheetTableGraphic).Flowsheet = Me
                        End If
                    Next

                End If

                If xdoc.Element("DWSIM_Simulation_Data").Element("Compounds") IsNot Nothing Then

                    'compounds

                    ' material streams and property packages hold the selected compound instances by
                    ' reference, so restore into the existing instances instead of replacing them;
                    ' only names missing from the flowsheet get a new instance
                    data = xdoc.Element("DWSIM_Simulation_Data").Element("Compounds").Elements.ToList

                    Dim restoredNames As New HashSet(Of String)

                    For Each xel As XElement In data
                        Dim cname = xel.Element("Name").Value
                        restoredNames.Add(cname)
                        If Not Options.SelectedComponents.ContainsKey(cname) Then
                            Dim obj As New ConstantProperties
                            obj.Name = cname
                            If Not AvailableCompounds.ContainsKey(obj.Name) Then AvailableCompounds.Add(obj.Name, obj)
                            Options.SelectedComponents.Add(obj.Name, obj)
                        End If
                    Next

                    For Each cname In Options.SelectedComponents.Keys.Where(Function(k) Not restoredNames.Contains(k)).ToList()
                        Options.SelectedComponents.Remove(cname)
                    Next

                    Parallel.ForEach(data, Sub(xel)
                                               Try
                                                   Options.SelectedComponents(xel.Element("Name").Value).LoadData(xel.Elements.ToList)
                                               Catch ex As Exception
                                                   excs.Add(New Exception(L10n.T("Error Loading Compound Information"), ex))
                                               End Try
                                           End Sub)

                    ResetCalculationStatus()

                End If

                If xdoc.Element("DWSIM_Simulation_Data").Element("DynamicProperties") IsNot Nothing Then

                    data = xdoc.Element("DWSIM_Simulation_Data").Element("DynamicProperties").Elements.ToList

                    Try

                        ExtraProperties = New ExpandoObject

                        If Not data Is Nothing Then
                            For Each xel As XElement In data
                                Try
                                    Dim propname = xel.Element("Name").Value
                                    Dim proptype = xel.Element("PropertyType").Value
                                    Dim assembly1 As Assembly = Nothing
                                    For Each assembly In AppDomain.CurrentDomain.GetAssemblies()
                                        If proptype.Contains(assembly.GetName().Name) Then
                                            assembly1 = assembly
                                            Exit For
                                        End If
                                    Next
                                    If assembly1 IsNot Nothing Then
                                        Dim ptype As Type = assembly1.GetType(proptype)
                                        Dim propval = Newtonsoft.Json.JsonConvert.DeserializeObject(xel.Element("Data").Value, ptype)
                                        DirectCast(ExtraProperties, IDictionary(Of String, Object))(propname) = propval
                                    ElseIf proptype = "System.String" Then
                                        ' the runtime may keep System.String in an assembly whose name is not part of the type name
                                        DirectCast(ExtraProperties, IDictionary(Of String, Object))(propname) = Newtonsoft.Json.JsonConvert.DeserializeObject(Of String)(xel.Element("Data").Value)
                                    End If
                                Catch ex As Exception
                                End Try
                            Next
                        End If

                    Catch ex As Exception

                        excs.Add(New Exception(L10n.T("Error Loading Dynamic Properties"), ex))

                    End Try

                End If

                If xdoc.Element("DWSIM_Simulation_Data").Element("PropertyPackages") IsNot Nothing Then

                    Options.PropertyPackages.Clear()

                    Dim pp As New PropertyPackages.RaoultPropertyPackage

                    data = xdoc.Element("DWSIM_Simulation_Data").Element("PropertyPackages").Elements.ToList

                    For Each xel As XElement In data
                        Try
                            xel.Element("Type").Value = xel.Element("Type").Value.Replace("DWSIM.DWSIM.SimulationObjects", "DWSIM.Thermodynamics")
                            Dim obj As PropertyPackages.PropertyPackage = Nothing
                            If xel.Element("Type").Value.Contains("ThermoC") Then
                                Dim thermockey As String = "ThermoC Bridge"
                                If AvailablePropertyPackages.ContainsKey(thermockey) Then
                                    obj = AvailablePropertyPackages(thermockey).ReturnInstance(xel.Element("Type").Value)
                                End If
                            Else
                                Dim ppkey As String = xel.Element("ComponentName").Value
                                If ppkey = "" Then
                                    obj = CType(New PropertyPackages.RaoultPropertyPackage().ReturnInstance(xel.Element("Type").Value), PropertyPackages.PropertyPackage)
                                Else
                                    Dim ptype = xel.Element("Type").Value
                                    If ppkey.Contains("1978") And ptype.Contains("PengRobinsonPropertyPackage") Then
                                        ptype = ptype.Replace("PengRobinson", "PengRobinson1978")
                                    End If
                                    If AvailablePropertyPackages.ContainsKey(ppkey) Then
                                        obj = AvailablePropertyPackages(ppkey).ReturnInstance(ptype)
                                    End If
                                End If
                            End If
                            DirectCast(obj, Interfaces.ICustomXMLSerialization).LoadData(xel.Elements.ToList)
                            Dim newID As String = Guid.NewGuid.ToString
                            If Options.PropertyPackages.ContainsKey(obj.UniqueID) Then obj.UniqueID = newID
                            obj.Flowsheet = Me
                            Options.PropertyPackages.Add(obj.UniqueID, obj)
                        Catch ex As Exception
                            excs.Add(New Exception(L10n.T("Error Loading Property Package Information"), ex))
                        End Try
                    Next


                End If

                If xdoc.Element("DWSIM_Simulation_Data").Element("SimulationObjects") IsNot Nothing Then

                    'CAPE-OPEN unit operations wrap a live COM object (ChemSep is an STA in-proc
                    'server): destroying it and creating another from the persisted data during
                    'the session brings the process down, so the live instance is kept and only
                    'rewired to the rebuilt graphic objects below
                    Dim livecouo = SimulationObjects.Values.OfType(Of CapeOpenUO).ToDictionary(Function(o) o.Name)

                    SimulationObjects.Clear()

                    data = xdoc.Element("DWSIM_Simulation_Data").Element("SimulationObjects").Elements.ToList

                    Dim objlist As New Concurrent.ConcurrentBag(Of SharedClasses.UnitOperations.BaseClass)

                    Dim fsuocount = (From go As GraphicObject In SimulationObjects.Values Where go.ObjectType = ObjectType.FlowsheetUO).Count

                    For Each xel In data
                        Try
                            Dim id As String = xel.<Name>.Value
                            Dim obj As SharedClasses.UnitOperations.BaseClass = Nothing
                            Dim reused As Boolean = False
                            If xel.Element("Type").Value.Contains("Streams.MaterialStream") Then
                                obj = New Streams.MaterialStream()
                            ElseIf xel.Element("Type").Value.Contains("CapeOpenUO") AndAlso livecouo.ContainsKey(id) Then
                                obj = livecouo(id)
                                reused = True
                            Else
                                Dim uokey As String = xel.Element("ComponentDescription").Value
                                If AvailableExternalUnitOperations.ContainsKey(uokey) Then
                                    obj = AvailableExternalUnitOperations(uokey).ReturnInstance(xel.Element("Type").Value)
                                Else
                                    obj = UnitOperations.Resolver.ReturnInstance(xel.Element("Type").Value)
                                End If
                            End If
                            Dim gobj As GraphicObject = (From go As GraphicObject In
                                                GraphicObjects.Values Where go.Name = id).SingleOrDefault
                            obj.GraphicObject = gobj
                            gobj.Owner = obj
                            obj.SetFlowsheet(Me)
                            If Not gobj Is Nothing Then
                                If Not reused Then obj.LoadData(xel.Elements.ToList)
                                If TypeOf obj Is Streams.MaterialStream Then
                                    For Each phase As BaseClasses.Phase In DirectCast(obj, Streams.MaterialStream).Phases.Values
                                        For Each c As ConstantProperties In Options.SelectedComponents.Values
                                            phase.Compounds(c.Name).ConstantProperties = c
                                        Next
                                    Next
                                ElseIf TypeOf obj Is CapeOpenUO Then
                                    If DirectCast(obj, CapeOpenUO)._seluo.Name.ToLower.Contains("chemsep") Then
                                        DirectCast(gobj, Shapes.CAPEOPENGraphic).ChemSep = True
                                        If gobj.Height = 40 And gobj.Width = 40 Then
                                            gobj.Width = 144
                                            gobj.Height = 180
                                        End If
                                    End If
                                ElseIf TypeOf obj Is Input Then
                                    GraphicObjectControlPanelModeEditors.SetInputDelegate(gobj, obj)
                                ElseIf TypeOf obj Is PIDController Then
                                    GraphicObjectControlPanelModeEditors.SetPIDDelegate(gobj, obj)
                                End If
                            End If
                            objlist.Add(obj)
                        Catch ex As Exception
                            excs.Add(New Exception(L10n.T("Error Loading Unit Operation Information"), ex))
                        End Try
                    Next

                    'simulation objects

                    For Each obj In objlist
                        Try
                            Dim id = obj.Name
                            SimulationObjects.Add(id, obj)
                        Catch ex As Exception
                            excs.Add(New Exception(L10n.T("Error Loading Unit Operation Information"), ex))
                        End Try
                    Next

                    For Each so As SharedClasses.UnitOperations.BaseClass In SimulationObjects.Values
                        Try
                            If TryCast(so, Adjust) IsNot Nothing Then
                                Dim so2 As Adjust = so
                                If SimulationObjects.ContainsKey(so2.ManipulatedObjectData.ID) Then
                                    so2.ManipulatedObject = SimulationObjects(so2.ManipulatedObjectData.ID)
                                    DirectCast(so2.GraphicObject, Shapes.AdjustGraphic).ConnectedToMv = so2.ManipulatedObject.GraphicObject
                                End If
                                If SimulationObjects.ContainsKey(so2.ControlledObjectData.ID) Then
                                    so2.ControlledObject = SimulationObjects(so2.ControlledObjectData.ID)
                                    DirectCast(so2.GraphicObject, Shapes.AdjustGraphic).ConnectedToCv = so2.ControlledObject.GraphicObject
                                End If
                                If SimulationObjects.ContainsKey(so2.ReferencedObjectData.ID) Then
                                    so2.ReferenceObject = SimulationObjects(so2.ReferencedObjectData.ID)
                                    DirectCast(so2.GraphicObject, Shapes.AdjustGraphic).ConnectedToRv = so2.ReferenceObject.GraphicObject
                                End If
                            End If
                            If TryCast(so, Spec) IsNot Nothing Then
                                Dim so2 As Spec = so
                                If SimulationObjects.ContainsKey(so2.TargetObjectData.ID) Then
                                    so2.TargetObject = SimulationObjects(so2.TargetObjectData.ID)
                                    DirectCast(so2.GraphicObject, Shapes.SpecGraphic).ConnectedToTv = so2.TargetObject.GraphicObject
                                End If
                                If SimulationObjects.ContainsKey(so2.SourceObjectData.ID) Then
                                    so2.SourceObject = SimulationObjects(so2.SourceObjectData.ID)
                                    DirectCast(so2.GraphicObject, Shapes.SpecGraphic).ConnectedToSv = so2.SourceObject.GraphicObject
                                End If
                            End If
                            If TryCast(so, CapeOpenUO) IsNot Nothing Then
                                DirectCast(so, CapeOpenUO).UpdateConnectors2()
                                DirectCast(so, CapeOpenUO).UpdatePortsFromConnectors()
                            End If
                        Catch ex As Exception
                            excs.Add(New Exception(L10n.T("Error Loading Unit Operation Connection Information"), ex))
                        End Try
                    Next

                End If

                If xdoc.Element("DWSIM_Simulation_Data").Element("ReactionSets") IsNot Nothing Then

                    'reactions

                    data = xdoc.Element("DWSIM_Simulation_Data").Element("ReactionSets").Elements.ToList

                    Options.ReactionSets.Clear()

                    For Each xel As XElement In data
                        Try
                            Dim obj As New ReactionSet()
                            obj.LoadData(xel.Elements.ToList)
                            Options.ReactionSets.Add(obj.ID, obj)
                        Catch ex As Exception
                            excs.Add(New Exception(L10n.T("Error Loading Reaction Set Information"), ex))
                        End Try
                    Next

                    data = xdoc.Element("DWSIM_Simulation_Data").Element("Reactions").Elements.ToList

                    Options.Reactions.Clear()

                    For Each xel As XElement In data
                        Try
                            Dim obj As New Reaction()
                            obj.LoadData(xel.Elements.ToList)
                            Options.Reactions.Add(obj.ID, obj)
                        Catch ex As Exception
                            excs.Add(New Exception(L10n.T("Error Loading Reaction Information"), ex))
                        End Try
                    Next

                End If

                If xdoc.Element("DWSIM_Simulation_Data").Element("DynamicsManager") IsNot Nothing Then

                    data = xdoc.Element("DWSIM_Simulation_Data").Element("DynamicsManager").Elements.ToList

                    Try
                        DirectCast(DynamicsManager, ICustomXMLSerialization).LoadData(data)
                    Catch ex As Exception
                        excs.Add(New Exception(L10n.T("Error Loading Dynamics Manager Information"), ex))
                    End Try

                End If

                If xdoc.Element("DWSIM_Simulation_Data").Element("ScriptItems") IsNot Nothing Then

                    Scripts = New Dictionary(Of String, Interfaces.IScript)

                    data = xdoc.Element("DWSIM_Simulation_Data").Element("ScriptItems").Elements.ToList

                    Dim i As Integer = 0
                    For Each xel As XElement In data
                        Try
                            Dim obj As New Script()
                            obj.LoadData(xel.Elements.ToList)
                            Scripts.Add(obj.ID, obj)
                        Catch ex As Exception
                            excs.Add(New Exception(L10n.T("Error Loading Script Item Information"), ex))
                        End Try
                        i += 1
                    Next

                End If

                If xdoc.Element("DWSIM_Simulation_Data").Element("ChartItems") IsNot Nothing Then

                    Charts = New Dictionary(Of String, Interfaces.IChart)

                    data = xdoc.Element("DWSIM_Simulation_Data").Element("ChartItems").Elements.ToList

                    Dim i As Integer = 0
                    For Each xel As XElement In data
                        Try
                            Dim obj As New SharedClasses.Charts.Chart()
                            obj.LoadData(xel.Elements.ToList)
                            Charts.Add(obj.ID, obj)
                        Catch ex As Exception
                            excs.Add(New Exception(L10n.T("Error Loading Chart Item Information"), ex))
                        End Try
                        i += 1
                    Next

                End If

                If xdoc.Element("DWSIM_Simulation_Data").Element("MessagesLog") IsNot Nothing Then

                    MessagesLog.Clear()

                    Try
                        data = xdoc.Element("DWSIM_Simulation_Data").Element("MessagesLog").Elements.ToList
                        For Each xel As XElement In data
                            MessagesLog.Add(xel.Value)
                        Next
                    Catch ex As Exception
                    End Try
                End If

        End Select

        If excs.Count > 0 Then

        End If

    End Sub

    Private Function GetSnapshotObjectID(xdoc As XDocument) As String

        Return xdoc.Element("DWSIM_Simulation_Data").Element("SimulationObjects").Elements.FirstOrDefault().<Name>.Value

    End Function

#End Region

#Region "    Undo/Redo"

    Sub AddUndoRedoAction(act As Interfaces.IUndoRedoAction) Implements IFlowsheet.AddUndoRedoAction

        If Options.EnabledUndoRedo AndAlso Me.MasterFlowsheet Is Nothing Then

            UndoStack.Push(New Tuple(Of SnapshotType, XDocument)(SnapshotType.All, GetSnapshot(SnapshotType.All)))

            RedoStack.Clear()

        End If

    End Sub

    Public Sub ProcessUndo()

        If Options.EnabledUndoRedo AndAlso UndoStack.Count > 0 Then
            Dim xdata = UndoStack.Pop()
            Options.EnabledUndoRedo = False
            'an exception in the restore must not leave Undo/Redo switched off for the rest of the session
            Try
                Dim current As XDocument = Nothing
                If xdata.Item1 = SnapshotType.ObjectData Then
                    Dim objID = GetSnapshotObjectID(xdata.Item2)
                    current = GetSnapshot(SnapshotType.ObjectData, SimulationObjects(objID))
                Else
                    current = GetSnapshot(xdata.Item1)
                End If
                If xdata.Item1 = SnapshotType.ObjectAddedOrRemoved Or xdata.Item1 = SnapshotType.All Then CloseOpenEditForms()
                RestoreSnapshot(xdata.Item2, xdata.Item1)
                UpdateInterface()
                UpdateOpenEditForms()
                RedoStack.Push(New Tuple(Of SnapshotType, XDocument)(xdata.Item1, current))
            Finally
                Options.EnabledUndoRedo = True
            End Try
        End If

    End Sub

    Public Sub ProcessRedo()

        If Options.EnabledUndoRedo AndAlso RedoStack.Count > 0 Then
            Dim xdata = RedoStack.Pop()
            Options.EnabledUndoRedo = False
            Try
                Dim current As XDocument = Nothing
                If xdata.Item1 = SnapshotType.ObjectData Then
                    Dim objID = GetSnapshotObjectID(xdata.Item2)
                    current = GetSnapshot(SnapshotType.ObjectData, SimulationObjects(objID))
                Else
                    current = GetSnapshot(xdata.Item1)
                End If
                If xdata.Item1 = SnapshotType.ObjectAddedOrRemoved Or xdata.Item1 = SnapshotType.All Then CloseOpenEditForms()
                RestoreSnapshot(xdata.Item2, xdata.Item1)
                UpdateInterface()
                UpdateOpenEditForms()
                UndoStack.Push(New Tuple(Of SnapshotType, XDocument)(xdata.Item1, current))
            Finally
                Options.EnabledUndoRedo = True
            End Try
        End If

    End Sub

    Public Overridable Function Clone() As IFlowsheet Implements IFlowsheet.Clone

        Throw New NotImplementedException()

    End Function

    Public Function GetResultIDs() As List(Of String) Implements IFlowsheet.GetResultIDs

        Dim props As New List(Of String) From {
            "Total GHG Mass Emissions",
            "Total GHG Molar Emissions",
            "Total CO2eq GHG Mass Emissions",
            "Total CO2eq GHG Molar Emissions",
            "Residual Mass Balance",
            "Total Energy Balance",
            "Total CAPEX",
            "Total OPEX"
        }

        Dim extraprops = DirectCast(Results.Additional, IDictionary(Of String, Object))

        For Each item In extraprops
            props.Add(item.Key)
        Next

        Return props

    End Function

    Public Function GetResultValue(id As String) As Double Implements IFlowsheet.GetResultValue

        Select Case id

            Case "Total GHG Mass Emissions"

                Return Results.GHGEmissionsSummary.TotalGHGMassEmission.ConvertFromSI(Options.SelectedUnitSystem.massflow)

            Case "Total GHG Molar Emissions"

                Return Results.GHGEmissionsSummary.TotalGHGMolarEmission.ConvertFromSI(Options.SelectedUnitSystem.molarflow)

            Case "Total CO2eq GHG Mass Emissions"

                Return Results.GHGEmissionsSummary.TotalCO2eqMassEmission.ConvertFromSI(Options.SelectedUnitSystem.massflow)

            Case "Total CO2eq GHG Molar Emissions"

                Return Results.GHGEmissionsSummary.TotalCO2eqMolarEmission.ConvertFromSI(Options.SelectedUnitSystem.molarflow)

            Case "Total CAPEX"

                Return Results.TotalCAPEX

            Case "Total OPEX"

                Return Results.TotalOPEX

            Case "Residual Mass Balance"

                Return Results.ResidualMassBalance.ConvertFromSI(Options.SelectedUnitSystem.massflow)

            Case "Total Energy Balance"

                Return Results.TotalEnergyBalance.ConvertFromSI(Options.SelectedUnitSystem.heatflow)

            Case Else

                Dim extraprops = DirectCast(Results.Additional, IDictionary(Of String, Object))

                If extraprops.ContainsKey(id) Then
                    Return Convert.ToDouble(extraprops(id))
                Else
                    Return Double.NaN
                End If

        End Select

    End Function

    Public Function GetResultUnits(id As String) As String Implements IFlowsheet.GetResultUnits

        Select Case id

            Case "Total GHG Mass Emissions"

                Return Options.SelectedUnitSystem.massflow

            Case "Total GHG Molar Emissions"

                Return Options.SelectedUnitSystem.molarflow

            Case "Total CO2eq GHG Mass Emissions"

                Return Options.SelectedUnitSystem.massflow

            Case "Total CO2eq GHG Molar Emissions"

                Return Options.SelectedUnitSystem.molarflow

            Case "Total CAPEX"

                Return "$"

            Case "Total OPEX"

                Return "$/year"

            Case "Residual Mass Balance"

                Return Options.SelectedUnitSystem.massflow

            Case "Total Energy Balance"

                Return Options.SelectedUnitSystem.heatflow

            Case Else

                Return ""

        End Select

    End Function

    Public Sub UpdateMassAndEnergyBalance() Implements IFlowsheet.UpdateMassAndEnergyBalance

        Dim equipments = SimulationObjects.Values.Where(Function(o) TypeOf o Is UnitOpBaseClass And TypeOf o IsNot IIndicator)

        Dim totalE As Double = 0.0

        For Each eq In equipments
            'check efficiency
            Dim eff As Nullable(Of Double)
            Dim props = eq.GetType().GetProperties()
            If props.Where(Function(p) p.Name = "Eficiencia").Count > 0 Then
                eff = Convert.ToDouble(eq.GetType().GetProperty("Eficiencia").GetValue(eq))
            ElseIf props.Where(Function(p) p.Name = "ThermalEfficiency").Count > 0 Then
                eff = Convert.ToDouble(eq.GetType().GetProperty("ThermalEfficiency").GetValue(eq))
            ElseIf props.Where(Function(p) p.Name = "Efficiency").Count > 0 Then
                eff = Convert.ToDouble(eq.GetType().GetProperty("Efficiency").GetValue(eq))
            ElseIf props.Where(Function(p) p.Name = "AdiabaticEfficiency").Count > 0 Then
                eff = Convert.ToDouble(eq.GetType().GetProperty("AdiabaticEfficiency").GetValue(eq))
            Else
                eff = Nothing
            End If
            Dim eb = eq.GetPowerGeneratedOrConsumed()
            totalE += eb
        Next

        Results.TotalEnergyBalance = totalE

        Dim streams = SimulationObjects.Values.Where(Function(o) TypeOf o Is IMaterialStream).Select(Function(o) DirectCast(o, MaterialStream))

        Dim totalM = 0.0

        For Each s In streams
            Dim mf = s.GetMassFlow()
            If Not s.GraphicObject.InputConnectors(0).IsAttached Then
                totalM += mf
            End If
            If Not s.GraphicObject.OutputConnectors(0).IsAttached Then
                totalM -= mf
            End If
        Next

        Results.ResidualMassBalance = totalM

    End Sub

    'Sub LoadExtenders()

    '    For Each extender In Extenders
    '        Try
    '            If extender.Level = ExtenderLevel.FlowsheetWindow Then
    '                For Each item In extender.Collection
    '                    item.SetMainWindow(Nothing)
    '                    item.SetFlowsheet(Me)
    '                    item.Run()
    '                Next
    '            End If
    '        Catch ex As Exception
    '            Logging.Logger.LogError("Extender Loading (Flowsheet)", ex)
    '            Console.WriteLine("Error loading extension '{0}': {1}", extender.DisplayText, ex.ToString())
    '        End Try
    '    Next

    'End Sub

    Sub UnloadExtenders()

        For Each extender In Extenders
            Try
                If extender.Level = ExtenderLevel.FlowsheetWindow Then
                    For Each item In extender.Collection
                        If TypeOf item Is IExtender3 Then
                            DirectCast(item, IExtender3).ReleaseResources()
                        Else
                            item.SetFlowsheet(Nothing)
                        End If
                    Next
                End If
            Catch ex As Exception
                Logging.Logger.LogError("Extender Unloading (Flowsheet)", ex)
            End Try
        Next

    End Sub

#End Region


#Region "    Cut/Copy/Paste Objects"

    Sub CutObjects(Optional ByVal addundo As Boolean = True)

        CopyObjects()

        Try

            Dim indexes As New ArrayList
            For Each gobj As GraphicObject In FlowsheetSurface.SelectedObjects.Values
                indexes.Add(gobj.Tag)
            Next
            For Each s As String In indexes
                Dim gobj As GraphicObject
                gobj = Me.GetFlowsheetGraphicObject(s)
                If Not gobj Is Nothing Then
                    DeleteSelectedObject(Me, New EventArgs(), gobj, False)
                    FlowsheetSurface.SelectedObjects.Remove(gobj.Name)
                End If
            Next

        Catch ex As Exception

        End Try

    End Sub

    ''' <summary>Copies the selected objects to the clipboard, with their data, property packages and compounds.</summary>
    Sub CopyObjects()

        Try
            SetClipboardText(GetObjectsXml())
        Catch ex As Exception
        End Try

    End Sub

    ''' <summary>
    ''' The objects as the clipboard carries them: their simulation data and drawings, the property packages and the
    ''' compounds of the flowsheet. With names, those objects; without, the selected ones.
    ''' </summary>
    Public Function GetObjectsXml(Optional names As IEnumerable(Of String) = Nothing) As String

        Dim chosen As HashSet(Of String) = If(names Is Nothing, Nothing, New HashSet(Of String)(names))
        Dim Picked = Function(so As ISimulationObject) If(chosen Is Nothing, so.GraphicObject IsNot Nothing AndAlso so.GraphicObject.Selected, chosen.Contains(so.Name))

        Dim xdoc As New XDocument()
        Dim xel As XElement

        xdoc.Add(New XElement("DWSIM_Simulation_Data"))

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("SimulationObjects"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("SimulationObjects")

        Dim graphics As New HashSet(Of String)
        For Each so As SharedClasses.UnitOperations.BaseClass In SimulationObjects.Values
            If Picked(so) Then
                xel.Add(New XElement("SimulationObject", {so.SaveData().ToArray()}))
                If so.GraphicObject IsNot Nothing Then graphics.Add(so.GraphicObject.Name)
            End If
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("GraphicObjects"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("GraphicObjects")

        For Each go As GraphicObject In FlowsheetSurface.DrawingObjects
            If Not go.IsConnector AndAlso graphics.Contains(go.Name) Then xel.Add(New XElement("GraphicObject", go.SaveData().ToArray()))
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("PropertyPackages"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("PropertyPackages")

        For Each pp In Options.PropertyPackages
            Dim createdms As Boolean = False
            If pp.Value.CurrentMaterialStream Is Nothing Then
                Dim ms As New Streams.MaterialStream("", "", Me, pp.Value)
                AddCompoundsToMaterialStream(ms)
                pp.Value.CurrentMaterialStream = ms
                createdms = True
            End If
            xel.Add(New XElement("PropertyPackage", {New XElement("ID", pp.Key),
                                                        pp.Value.SaveData().ToArray()}))
            If createdms Then pp.Value.CurrentMaterialStream = Nothing
        Next

        xdoc.Element("DWSIM_Simulation_Data").Add(New XElement("Compounds"))
        xel = xdoc.Element("DWSIM_Simulation_Data").Element("Compounds")

        For Each cp As ConstantProperties In Options.SelectedComponents.Values
            xel.Add(New XElement("Compound", cp.SaveData().ToArray()))
        Next

        Return xdoc.ToString()

    End Function

    ''' <summary>Pastes the objects on the clipboard (copied with <see cref="CopyObjects"/>) next to where they were.</summary>
    Sub PasteObjects(Optional ByVal addundo As Boolean = True)

        Try
            PasteObjectsXml(GetClipboardText())
        Catch ex As Exception
        End Try

    End Sub

    ''' <summary>
    ''' Adds copies of the objects in <paramref name="xml"/> (from <see cref="GetObjectsXml"/>), moved by
    ''' <paramref name="shift"/>, with their data, and selects them. A tag the flowsheet already has gets "_copy". A
    ''' property package the flowsheet already has is used as it is; one from another flowsheet comes in as a copy,
    ''' tagged "(C)". Returns the new objects.
    ''' </summary>
    Public Function PasteObjectsXml(xml As String, Optional shift As Integer = 40) As List(Of ISimulationObject)

        Dim pasted As New List(Of ISimulationObject)

        Dim pkey As String = New Random().Next().ToString & "_"

        Dim excs As New Concurrent.ConcurrentBag(Of Exception)

        Dim xdoc As XDocument = XDocument.Parse(xml)

        Dim data As List(Of XElement) = xdoc.Element("DWSIM_Simulation_Data").Element("GraphicObjects").Elements.ToList

        AddGraphicObjects(data, excs, pkey, shift, True)

        Dim pp As New PropertyPackages.RaoultPropertyPackage()

        data = xdoc.Element("DWSIM_Simulation_Data").Element("Compounds").Elements.ToList

        Dim complist As New List(Of ConstantProperties)

        For Each xel As XElement In data
            Dim obj As New ConstantProperties
            obj.LoadData(xel.Elements.ToList)
            complist.Add(obj)
        Next

        For Each comp In complist
            If Not AvailableCompounds.ContainsKey(comp.Name) Then
                AvailableCompounds.Add(comp.Name, comp)
                AddCompound(comp.Name)
            End If
        Next

        ' the property package of each pasted object: the flowsheet's own when it has it (a paste within the same
        ' flowsheet), else a copy of the one that came with the objects
        Dim ppmap As New Dictionary(Of String, String)

        data = xdoc.Element("DWSIM_Simulation_Data").Element("PropertyPackages").Elements.ToList

        For Each xel As XElement In data
            Try
                Dim id = xel.Element("ID")?.Value
                If id IsNot Nothing AndAlso Options.PropertyPackages.ContainsKey(id) Then
                    ppmap(id) = id
                    Continue For
                End If
                Dim obj As Thermodynamics.PropertyPackages.PropertyPackage = pp.ReturnInstance(xel.Element("Type").Value)
                obj.LoadData(xel.Elements.ToList)
                Dim original = obj.UniqueID
                obj.UniqueID = pkey & obj.UniqueID
                obj.Tag = obj.Tag & " (C)"
                obj.Flowsheet = Me
                Me.Options.PropertyPackages.Add(obj.UniqueID, obj)
                ppmap(original) = obj.UniqueID
                If id IsNot Nothing Then ppmap(id) = obj.UniqueID
            Catch ex As Exception
                excs.Add(New Exception(L10n.T("Error Loading Property Package Information"), ex))
            End Try
        Next

        data = xdoc.Element("DWSIM_Simulation_Data").Element("SimulationObjects").Elements.ToList

        FlowsheetSurface.SelectedObject = Nothing
        FlowsheetSurface.SelectedObjects.Clear()

        Dim objlist As New Concurrent.ConcurrentBag(Of ISimulationObject)

        For Each xel As XElement In data
            Dim id As String = pkey & xel.<Name>.Value
            Dim obj As SharedClasses.UnitOperations.BaseClass = Nothing
            If xel.Element("Type").Value.Contains("MaterialStream") Then
                obj = pp.ReturnInstance(xel.Element("Type").Value)
            Else
                obj = UnitOperations.Resolver.ReturnInstance(xel.Element("Type").Value)
            End If
            Dim gobj As GraphicObject = (From go As GraphicObject In
                                FlowsheetSurface.DrawingObjects Where go.Name = id).SingleOrDefault
            If gobj Is Nothing Then Continue For
            obj.GraphicObject = gobj
            gobj.Owner = obj
            obj.SetFlowsheet(Me)
            obj.LoadData(xel.Elements.ToList)
            If TypeOf obj Is Streams.MaterialStream Then
                For Each phase As BaseClasses.Phase In DirectCast(obj, Streams.MaterialStream).Phases.Values
                    For Each c As ConstantProperties In Options.SelectedComponents.Values
                        If Not phase.Compounds.ContainsKey(c.Name) Then phase.Compounds.Add(c.Name, New Compound(c.Name, "") With {.ConstantProperties = c})
                        phase.Compounds(c.Name).ConstantProperties = c
                    Next
                Next
            End If
            Dim mapped As String = Nothing
            If TypeOf obj Is Streams.MaterialStream Then
                Dim ms = DirectCast(obj, Streams.MaterialStream)
                If ppmap.TryGetValue(ms._ppid, mapped) Then ms.PropertyPackage = Me.Options.PropertyPackages(mapped)
            ElseIf TypeOf obj Is UnitOpBaseClass Then
                Dim uo = DirectCast(obj, UnitOpBaseClass)
                If uo._ppid <> "" AndAlso ppmap.TryGetValue(uo._ppid, mapped) Then uo.PropertyPackage = Me.Options.PropertyPackages(mapped)
            End If
            objlist.Add(obj)
        Next

        pp.Dispose()
        pp = Nothing

        AddSimulationObjects(objlist, excs)

        For Each obj In objlist
            If FlowsheetSurface.SelectedObject Is Nothing Then FlowsheetSurface.SelectedObject = obj.GraphicObject
            FlowsheetSurface.SelectedObjects.Add(obj.Name, obj.GraphicObject)
            pasted.Add(obj)
        Next

        Return pasted

    End Function


    Public Sub RestoreLastSuccessfulSolutionState() Implements IFlowsheet.RestoreLastSuccessfulSolutionState

        Dim data = Newtonsoft.Json.JsonConvert.DeserializeObject(Of List(Of XElement))(LastSuccessfulSolutionState)
        LoadProcessData(data)

    End Sub

    Public Sub SaveCurrentStateAsLastSuccessfulSolution() Implements IFlowsheet.SaveCurrentStateAsLastSuccessfulSolution

        Try
            LastSuccessfulSolutionState = Newtonsoft.Json.JsonConvert.SerializeObject(GetProcessData())
        Catch ex As Exception
        End Try

    End Sub

    ''' <summary>
    ''' The flowsheet picture stored in .dwxmz files for the welcome screens, or Nothing for an empty
    ''' flowsheet. The zoom and the positions of the objects aren't changed.
    ''' </summary>
    Public Function GetPreviewPng() As Byte()
        Try
            If FlowsheetSurface.Flowsheet Is Nothing Then FlowsheetSurface.Flowsheet = Me
            Return FlowsheetSurface.RenderThumbnailPng(SharedClasses.FlowsheetFileInfo.PreviewMaxWidth, SharedClasses.FlowsheetFileInfo.PreviewMaxHeight)
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    Public Sub SavePFDScreenshotToPNG(pngfilepath As String) Implements IFlowsheet.SavePFDScreenshotToPNG

        ' UpdateCanvas returns without drawing when the surface has no flowsheet reference, which is
        ' the case on the headless/automation path (only the graphic objects get one). Set it so the
        ' screenshot actually renders the objects.
        FlowsheetSurface.Flowsheet = Me

        If Not Settings.AutomationMode Then
            Dim scale = Settings.DpiScale
            Using bmp As New SKBitmap(GetFlowsheetSurfaceWidth() * scale, GetFlowsheetSurfaceHeight() * scale)
                Using canvas As New SKCanvas(bmp)
                    canvas.Scale(1.0)
                    FlowsheetSurface.UpdateCanvas(canvas)
                    Dim d = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Png, 100)
                    If File.Exists(pngfilepath) Then File.Delete(pngfilepath)
                    Using str As New FileStream(pngfilepath, FileMode.CreateNew)
                        d.SaveTo(str)
                    End Using
                End Using
            End Using
        Else
            Using bmp As New SKBitmap(1920, 1080)
                Using canvas As New SKCanvas(bmp)
                    canvas.Scale(1.0)
                    'Headless surfaces never receive their owner (UpdateCanvas draws
                    'nothing without it) and keep zoom/offset at defaults that can leave
                    'every object outside the captured area; wire and frame them first.
                    If FlowsheetSurface.Flowsheet Is Nothing Then FlowsheetSurface.Flowsheet = Me
                    FlowsheetSurface.ZoomAll(1920, 1080)
                    'ZoomAll frames the shapes but not their tag labels; back off a little
                    'so text on the right and bottom edges is not clipped.
                    FlowsheetSurface.Zoom *= 0.9
                    FlowsheetSurface.UpdateCanvas(canvas)
                    Dim d = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Png, 100)
                    If File.Exists(pngfilepath) Then File.Delete(pngfilepath)
                    Using str As New FileStream(pngfilepath, FileMode.CreateNew)
                        d.SaveTo(str)
                    End Using
                End Using
            End Using
        End If

    End Sub

#End Region


End Class

