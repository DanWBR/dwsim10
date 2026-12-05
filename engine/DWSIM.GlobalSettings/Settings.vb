Imports System.Threading
Imports System.IO
Imports System.Reflection
Imports System.Runtime.InteropServices
Imports Python.Runtime

Public Class Settings

    Public Enum Platform
        Windows
        Linux
        Mac
    End Enum

    Public Enum WindowsPlatformRenderer
        WinForms = 0
        WinForms_Direct2D = 1
        WPF = 2
        Gtk2 = 3
        Gtk3 = 4
    End Enum

    Public Enum LinuxPlatformRenderer
        Gtk2 = 0
        WinForms = 1
        Gtk3 = 2
    End Enum

    Public Enum MacOSPlatformRenderer
        MonoMac = 0
        Gtk2 = 1
        WinForms = 2
        Gtk3 = 3
    End Enum

    Public Enum SkiaCanvasRenderer
        CPU = 0
        OpenGL = 1
    End Enum

    Public Enum AIAssistedConvergenceMode
        Disabled = 0
        Provide_Initial_Estimates = 1
        Provide_Initial_Estimates_2Pass = 2
        Provide_Initial_Estimates_and_Solutions = 3
        Provide_Solutions = 4
        Provide_Initial_Estimates_and_Solutions_2Pass = 5
    End Enum

    Public Shared Property WindowsRenderer As WindowsPlatformRenderer = WindowsPlatformRenderer.WinForms

    Public Shared Property LinuxRenderer As LinuxPlatformRenderer = LinuxPlatformRenderer.Gtk3

    Public Shared Property MacOSRenderer As MacOSPlatformRenderer = MacOSPlatformRenderer.MonoMac

    Public Shared Property FlowsheetRenderer As SkiaCanvasRenderer = SkiaCanvasRenderer.CPU

    Private Shared _tcks As CancellationTokenSource
    Public Shared Property TaskCancellationTokenSource As CancellationTokenSource
        Get
            If _tcks Is Nothing Then _tcks = New CancellationTokenSource
            Return _tcks
        End Get
        Set(value As CancellationTokenSource)
            _tcks = value
        End Set
    End Property

    Private Shared _comode As Boolean = False

    Public Shared Property CAPEOPENMode As Boolean
        Get
            Return _comode
        End Get
        Set(value As Boolean)
            _comode = value
        End Set
    End Property
    Public Shared Property ExcelMode As Boolean = False

    Public Shared Property MaxDegreeOfParallelism As Integer
        Get
            Return -1
        End Get
        Set(value As Integer)
            'do nothing
        End Set
    End Property

    Public Shared Property UseSIMDExtensions As Boolean = False
    Public Shared Property EnableParallelProcessing As Boolean = True
    Public Shared Property EnableGPUProcessing As Boolean = False
    Public Shared Property CudafyTarget As Integer = 0
    Public Shared Property CudafyDeviceID As Integer = 0
    Public Shared Property DebugLevel As Integer = 0
    Public Shared Property MaxThreadMultiplier As Integer = 8
    Public Shared Property SolverTimeoutSeconds As Integer = 3600
    Public Shared Property SolverMode As Integer = 1
    Public Shared Property ServiceBusConnectionString As String = ""
    Public Shared Property CalculatorStopRequested As Boolean
    Public Shared Property CalculatorActivated As Boolean
    Public Shared Property CalculatorBusy As Boolean
    Public Shared Property ServerIPAddress As String = ""
    Public Shared Property ServerPort As Integer = 0

    ''' <summary>The old name of <see cref="UILanguage"/>; it reads and writes the same value.</summary>
    Public Shared Property CurrentCulture As String
        Get
            Return UILanguage
        End Get
        Set(value As String)
            UILanguage = value
        End Set
    End Property

    ''' <summary>
    ''' Set by the DWSIM Assistant extension when it loads: opens the assistant for a flowsheet and asks
    ''' it about a message the user sees. The arguments are the flowsheet, the name of the object the
    ''' message is about ("" when it isn't about one object) and the message ("" to use the object's
    ''' own error). The interfaces offer "Ask the DWSIM Assistant" only while it is set.
    ''' </summary>
    Public Shared Property AskAssistant As Action(Of Object, String, String)

    ''' <summary>
    ''' Set by the DWSIM Assistant extension when it loads: starts the assistant's servers for a
    ''' flowsheet, when they aren't running yet, and returns the address of its chat (a ws:// URL on
    ''' this computer that carries the session's token). It takes seconds the first time, so it must
    ''' not run on the interface thread, and it throws when the assistant doesn't start. The DWSIM 3D
    ''' window talks to the assistant through it.
    ''' </summary>
    Public Shared Property AssistantEndpoint As Func(Of Object, String)

    ''' <summary>
    ''' Set by the CAD Tools extension when it loads: opens the piping isometric import for a Pipe Segment.
    ''' The arguments are the flowsheet, the name of the pipe segment, and what to run once the import
    ''' closes (True when it wrote a hydraulic profile). The Pipe Segment editors offer "Import from
    ''' Isometric" only while it is set.
    ''' </summary>
    Public Shared Property ImportPipeIsometric As Action(Of Object, String, Action(Of Boolean))

    ''' <summary>
    ''' Set by the Operator Training extension: runs an operation of the field operator of the 3D window
    ''' (a valve turned by hand, a bypass, a valve only in the field) in the training session of a
    ''' flowsheet, so that it goes into the session's journal. The arguments are the flowsheet and the
    ''' operation as JSON (kind, target, value, writes, text, who); it returns True when it took the
    ''' operation, and False when the flowsheet does not have a session, and DWSIM then applies it itself.
    ''' </summary>
    Public Shared Property FieldOperationHandler As Func(Of Object, String, Boolean)

    ''' <summary>
    ''' Set by the 3D window extension: whether a field operator is connected to the field station of a
    ''' flowsheet. An operator training session then runs its clock in real time, since walking and turning
    ''' a valve take the time they take.
    ''' </summary>
    Public Shared Property FieldStationActive As Func(Of Object, Boolean)

    ''' <summary>
    ''' Set by the 3D window extension: sends a radio message (flowsheet, text, who says it) from the board
    ''' to the field operator connected to the field station of a flowsheet. The Operator Training
    ''' extension calls it when the board operator or the instructor speaks on the radio.
    ''' </summary>
    Public Shared Property FieldRadioToField As Action(Of Object, String, String)

    ''' <summary>
    ''' Set by a digital twin extension: the twin's view of a flowsheet as JSON, for the 3D window, or
    ''' Nothing when the flowsheet does not have a twin. The JSON holds the plant time, a status line and
    ''' the tags compared with the model ("tags": id of the object the tag belongs to, label, plant and
    ''' model values, units, residual in percent, quality).
    ''' </summary>
    Public Shared Property TwinValuesProvider As Func(Of Object, String)

    ''' <summary>
    ''' Set by a digital twin extension: the recent history of the plant and model values of the tags on an
    ''' object (flowsheet, object id) as JSON ("series": label to [[time s, plant, model], ...]), or Nothing.
    ''' </summary>
    Public Shared Property TwinTrendProvider As Func(Of Object, String, String)

    ''' <summary>
    ''' Set by a digital twin extension: answers a request of the 3D window about the twin (flowsheet,
    ''' request JSON with "type" twin.*) with a reply JSON, or Nothing when the flowsheet does not have a
    ''' twin. The 3D link forwards these requests (values at a time, a field reading, the maintenance notes).
    ''' </summary>
    Public Shared Property TwinRequestHandler As Func(Of Object, String, String)

    Public Shared DefaultEditFormLocation As Integer = 8

    Public Shared SolverBreakOnException As Boolean = False
    Public Shared Property SelectedGPU As String = ""

    ''' <summary>
    ''' The language of the interface ("en", "pt-BR"...). It changes only the texts, never the culture
    ''' of the numbers, and the interface applies it when it starts. The settings file keeps it in
    ''' [Localization] UILanguage.
    ''' </summary>
    Public Shared Property UILanguage As String = "en"

    ''' <summary>
    ''' True when the user hasn't chosen a language: the interface then follows the language of
    ''' the system, and the hosts set <see cref="UILanguage"/> to it when they start. The settings
    ''' file keeps it in [Localization] FollowSystemLanguage.
    ''' </summary>
    Public Shared Property UILanguageFollowsSystem As Boolean = True

    ''' <summary>The old name of <see cref="UILanguage"/>; it reads and writes the same value.</summary>
    Public Shared Property CultureInfo As String
        Get
            Return UILanguage
        End Get
        Set(value As String)
            UILanguage = value
        End Set
    End Property

    Public Shared Property InitializedCOPPM As Boolean = False
    Public Shared Property ExcelErrorHandlingMode As Integer = 0
    Public Shared Property ExcelFlashSettings As String = ""

    Public Shared Property UserInteractionsDatabases As New List(Of String)

    Public Shared Property UserDatabases As New List(Of String)

    Public Shared Property HideSolidPhaseFromCAPEOPENComponents As Boolean = True

    Public Shared Property DrawingAntiAlias As Boolean = True

    Public Shared Property AutomationMode As Boolean = False

    Public Shared Property OctavePath As String = ""

    Public Shared Property OctaveTimeoutInMinutes As Double = 5

    Public Shared Property CurrentEnvironment As Integer = 0

    Public Shared Property CurrentPlatform As String = "Windows"

    Public Shared Property PythonPath As String = ""

    ''' <summary>Folder of SolidCraft (solidcraft-cli) for the 3D plant model; empty to look in the usual places.</summary>
    Public Shared Property SolidCraftPath As String = ""

    ''' <summary>What the 3D plant model draws (JSON, see the SolidCraft extension's ExportOptions); empty for the defaults.</summary>
    Public Shared Property SolidCraftOptions As String = ""

    Public Shared Property PythonTimeoutInMinutes As Double = 1

    Public Shared Property PythonInitialized As Boolean = False

    ''' <summary>
    ''' True when DWSIM runs inside a Python process (pythonnet) and uses the interpreter of that
    ''' process. DWSIM never shuts that interpreter down.
    ''' </summary>
    Public Shared Property PythonHosted As Boolean = False

    Public Shared Property EnableBackupCopies As Boolean = True

    Public Shared Property SaveExistingFile As Boolean = True

    Public Shared Property BackupInterval As Integer = 5

    Public Shared Property UserUnits As String = "{ }"

    Public Shared Property MostRecentFiles As New List(Of String)

    Public Shared Property ResultsReportFontSize As Integer = 10

    Public Shared Property OldUI As Boolean = True


    ''' <summary>When an update check finds a newer release, offer to download and install it (otherwise
    ''' only point to the release page).</summary>
    Public Shared AutomaticUpdates As Boolean = True


    Public Shared CurrentVersion As String = ""


    Public Shared CurrentRunningVersion As String = ""

    Public Shared Property CalculationRequestID As String = ""

    Private Shared _InspectorEnabled As Boolean = False
    Private Shared _InspectorSuspendCount As Integer = 0

    ''' <summary>
    ''' The user's Inspector setting. It reads False while a calculation has suspended the Inspector
    ''' (SuspendInspector / ResumeInspector), without changing what the user chose.
    ''' </summary>
    Public Shared Property InspectorEnabled As Boolean
        Get
            Return _InspectorEnabled AndAlso Threading.Volatile.Read(_InspectorSuspendCount) = 0
        End Get
        Set(value As Boolean)
            _InspectorEnabled = value
        End Set
    End Property

    ''' <summary>
    ''' Turns the Inspector off for the duration of a calculation (parallel regions whose threads must not
    ''' write reports), without overwriting the user's setting: a calculation that saved the setting, set it
    ''' to False and wrote the saved value back undid a change the user made in the meantime, and two such
    ''' calculations on different threads could leave either value behind. Calls nest; pair each with
    ''' ResumeInspector in a Finally block.
    ''' </summary>
    Public Shared Sub SuspendInspector()
        Threading.Interlocked.Increment(_InspectorSuspendCount)
    End Sub

    Public Shared Sub ResumeInspector()
        Threading.Interlocked.Decrement(_InspectorSuspendCount)
    End Sub

    Public Shared Property ClearInspectorHistoryOnNewCalculationRequest As Boolean = True

    Public Shared Property EditorFontSize As Integer = -1

    Public Shared Property EditorTextBoxFixedSize As Boolean = True

    Public Shared Property EditorTextBoxFixedSizeWidth As Integer = 180

    Public Shared Property EditOnSelect As Boolean = True

    Public Shared Property CallSolverOnEditorPropertyChanged As Boolean = True

    Public Shared Property DpiScale As Double = 1.0

    Public Shared Property DarkMode As Boolean = False

    ''' <summary>Interface scaling factor of the cross-platform interface (the classic interface
    ''' overwrites it with the display DPI at startup). Fresh installs start at 0.9, which fits
    ''' the WinForms proportions; a value saved in the settings file wins.</summary>
    Public Shared Property UIScalingFactor As Double = 0.9

    Public Shared Property ObjectEditor As Integer = 0

    Public Shared Property CrossPlatformUIItemSpacing As Integer = 5

    Public Shared Property EnableCustomTouchBar As Boolean = True

    Public Shared Property CheckForUpdates As Boolean = True

    ''' <summary>The system of units given to a new simulation.</summary>
    Public Shared Property PreferredSystemOfUnits As String = "SI"

    ''' <summary>Whether a user compound replaces the one already loaded under the same name.</summary>
    Public Shared Property ReplaceComps As Boolean = True

    ''' <summary>Whether the extensions and plugins in the application folder are loaded at startup.</summary>
    Public Shared Property LoadExtensionsAndPlugins As Boolean = True

    ''' <summary>Where the backup copies are written. Empty means the default folder.</summary>
    Public Shared Property BackupFolder As String = ""

    ''' <summary>Whether the flowsheet is calculated again after an undo or a redo.</summary>
    Public Shared Property UndoRedoRecalculateFlowsheet As Boolean = False

    Public Shared TranslatorActivated As Boolean = False

    Public Shared TranslatorLanguage As String = ""

    Public Shared LockModelParameters As Boolean = False

    Public Shared IsGTKRenderer As Boolean = False

    Public Shared LinuxDisplayDPI As Double = 96.0

    Public Shared AIAssistedConvergenceLevel As AIAssistedConvergenceMode = AIAssistedConvergenceMode.Disabled

    <DllImport("kernel32.dll", SetLastError:=True)> Public Shared Function AddDllDirectory(lpPathName As String) As Boolean

    End Function

    Shared Sub New()

        PreferHostPythonRuntime()

    End Sub

    ''' <summary>
    ''' Inside a Python process that already runs pythonnet, binds the references of the DWSIM
    ''' assemblies to Python.Runtime to the copy the host loaded and initialized, so the process
    ''' keeps a single Python.NET runtime and a single import hook. Must not use any Python.Runtime
    ''' type: it runs before the first method that does is compiled.
    ''' </summary>
    Private Shared Sub PreferHostPythonRuntime()

        Try
            Dim wanted = GetType(Settings).Assembly.GetReferencedAssemblies().FirstOrDefault(Function(a) a.Name = "Python.Runtime")
            If wanted Is Nothing Then Return
            Dim loaded = AppDomain.CurrentDomain.GetAssemblies().Where(Function(a) a.GetName().Name = "Python.Runtime").ToList()
            If loaded.Count <> 1 Then Return
            Dim host = loaded(0)
            If host.IsDynamic OrElse String.IsNullOrEmpty(host.Location) Then Return
            If String.Equals(Path.GetDirectoryName(host.Location), Path.GetDirectoryName(GetType(Settings).Assembly.Location),
                             StringComparison.OrdinalIgnoreCase) Then Return
            Dim isInit = host.GetType("Python.Runtime.PythonEngine")?.GetProperty("IsInitialized", BindingFlags.Public Or BindingFlags.Static)
            If isInit Is Nothing OrElse Not CBool(isInit.GetValue(Nothing)) Then Return
            Dim gil = host.GetType("Python.Runtime.Py")?.GetMethod("GIL", Type.EmptyTypes)
            Dim exec = host.GetType("Python.Runtime.PythonEngine").GetMethods(BindingFlags.Public Or BindingFlags.Static).FirstOrDefault(
                Function(m) m.Name = "Exec" AndAlso m.GetParameters().Length > 0 AndAlso m.GetParameters()(0).ParameterType Is GetType(String))
            If gil Is Nothing OrElse exec Is Nothing Then Return
            AddHandler AppDomain.CurrentDomain.AssemblyResolve,
                Function(sender, e) If(New AssemblyName(e.Name).Name = "Python.Runtime", host, Nothing)
            ' Bind the reference once from the host side. Loaded from here, the reference would be
            ' found beside the DWSIM assemblies; asked by the host runtime, it is not found beside
            ' that one either, goes through AssemblyResolve and comes back as the host copy, and the
            ' binder reuses that answer for every later reference from the DWSIM assemblies.
            Using DirectCast(gil.Invoke(Nothing, Nothing), IDisposable)
                Dim args(exec.GetParameters().Length - 1) As Object
                ' no names are bound: the code may run with the globals of the caller's module
                args(0) = "__import__('System').Reflection.Assembly.Load('" & wanted.FullName & "')"
                exec.Invoke(Nothing, args)
            End Using
        Catch ex As Exception
        End Try

    End Sub

    Public Shared Sub InitializePythonEnvironment(Optional ByVal pythonpath As String = "")

        ' inside a Python process the interpreter is already running: use it as it is
        If Not Settings.PythonInitialized AndAlso PythonEngine.IsInitialized Then
            PythonInitialized = True
            PythonHosted = True
            DWSIM.Logging.Logger.LogInfo("Using the Python interpreter of the host process")
            Return
        End If

        If Not Settings.PythonInitialized Then

            If Settings.RunningPlatform() = Platform.Windows Then

                If pythonpath = "" Then
                    pythonpath = Settings.PythonPath
                End If

                If Not Directory.Exists(pythonpath) Then
                    Throw New Exception("Please set the path to a valid Python distribution folder in General Settings and try again.")
                End If

                Try
                    SetPythonPath(pythonpath)
                    PythonEngine.PythonHome = pythonpath
                    PythonEngine.Initialize()
                    PythonEngine.BeginAllowThreads()
                    PythonInitialized = True
                    DWSIM.Logging.Logger.LogInfo("Python Path set to " + pythonpath)
                Catch ex As Exception
                    DWSIM.Logging.Logger.LogError("Python Initialization Error", ex)
                    Throw ex
                End Try

            Else

                If pythonpath = "" Then
                    pythonpath = Settings.PythonPath
                End If

                If Not File.Exists(pythonpath) Then
                    Throw New Exception("Please set the path to the Python shared library file (for example /usr/lib/x86_64-linux-gnu/libpython3.12.so.1.0) in General Settings and try again.")
                End If

                Try
                    Runtime.PythonDLL = pythonpath
                    PythonEngine.Initialize()
                    PythonEngine.BeginAllowThreads()
                    PythonInitialized = True
                    DWSIM.Logging.Logger.LogInfo("Python Library Path set to " + pythonpath)
                Catch ex As Exception
                    DWSIM.Logging.Logger.LogError("Python Initialization Error", ex)
                    Throw ex
                End Try

            End If


        End If

    End Sub

    Public Shared Sub ShutdownPythonEnvironment()

        If PythonInitialized AndAlso Not PythonHosted Then
            Try
                PythonEngine.Shutdown()
            Catch ex As Exception
                DWSIM.Logging.Logger.LogError("Python Shutdown Error", ex)
            End Try
            PythonInitialized = False
        End If

    End Sub

    Private Shared Sub SetPythonPath(Optional ByVal pythonpath As String = "")

        If RunningPlatform() = Platform.Windows Then

            Dim ppath As String = GlobalSettings.Settings.PythonPath
            If pythonpath <> "" Then ppath = pythonpath

            If ppath = "" Then
                Throw New Exception("Python Binaries Path is not defined correctly.")
            End If

            Dim append As String = ppath + ";" + Path.Combine(ppath, "Library", "bin") + ";"

            ' Set Path (the distribution first, then what the process already had)
            Environment.SetEnvironmentVariable("PATH", append + Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Process), EnvironmentVariableTarget.Process)
            ' Set PythonHome; with it the interpreter finds Lib and site-packages by itself, so PYTHONPATH stays as it is
            Environment.SetEnvironmentVariable("PYTHONHOME", ppath, EnvironmentVariableTarget.Process)

            'set PYDLL
            Dim pydll = FindPythonDll(ppath)
            If pydll IsNot Nothing Then
                Environment.SetEnvironmentVariable("PYTHONNET_PYDLL", pydll, EnvironmentVariableTarget.Process)
                Runtime.PythonDLL = pydll
                DWSIM.Logging.Logger.LogInfo("Python Runtime DLL path set to " + pydll)
            Else
                Throw New Exception("Could not find the Python library (python3XY.dll) in the defined Python path.")
            End If

            AddDllDirectory(ppath)
            AddDllDirectory(Path.Combine(ppath, "Library", "bin"))

        End If

    End Sub

    ''' <summary>
    ''' The versioned CPython library of a Windows distribution folder (python3XY.dll). python3.dll
    ''' only forwards the stable ABI and pythonXY_d.dll is a debug build; neither hosts Python.NET.
    ''' With more than one candidate, the one that matches the version of python.exe wins.
    ''' </summary>
    Friend Shared Function FindPythonDll(folder As String) As String

        Dim rx As New System.Text.RegularExpressions.Regex("^python3(\d+)\.dll$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
        Dim found = Directory.GetFiles(folder, "python3*.dll").Where(Function(f) rx.IsMatch(Path.GetFileName(f))).ToList()
        If found.Count <= 1 Then Return found.FirstOrDefault()

        Dim minor = Function(f As String) Integer.Parse(rx.Match(Path.GetFileName(f)).Groups(1).Value)
        Dim exe = Path.Combine(folder, "python.exe")
        If File.Exists(exe) Then
            Dim fv = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe)
            If fv.FileMajorPart = 3 Then
                Dim match = found.FirstOrDefault(Function(f) minor(f) = fv.FileMinorPart)
                If match IsNot Nothing Then Return match
            End If
        End If
        Return found.OrderByDescending(minor).First()

    End Function

    Shared Sub LoadExcelSettings(Optional ByVal configfile As String = "")

        Dim configfiledir = GetConfigFileDir()

        If Not Directory.Exists(configfiledir) Then Directory.CreateDirectory(configfiledir)

        If configfile = "" Then configfile = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar + "dwsim.ini"

        If Not File.Exists(configfile) Then File.Copy(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar + "default.ini", configfile)

        Dim source As New IniConfigSource(configfile)
        Dim col As String()

        UserDatabases.Clear()

        With source
            col = .Configs("UserDatabases").GetValues()
            For Each str As String In col
                UserDatabases.Add(str)
            Next
        End With

        UserInteractionsDatabases.Clear()

        With source
            col = .Configs("UserInteractionsDatabases").GetValues()
            For Each str As String In col
                UserInteractionsDatabases.Add(str)
            Next
        End With

        EnableParallelProcessing = source.Configs("Misc").GetBoolean("EnableParallelProcessing", False)
        MaxDegreeOfParallelism = source.Configs("Misc").GetInt("MaxDegreeOfParallelism", -1)
        UseSIMDExtensions = source.Configs("Misc").GetBoolean("UseSIMDExtensions", True)

        EnableGPUProcessing = source.Configs("Misc").GetBoolean("EnableGPUProcessing", False)
        SelectedGPU = source.Configs("Misc").GetString("SelectedGPU", "")
        CudafyTarget = source.Configs("Misc").GetInt("CudafyTarget", 0)
        CudafyDeviceID = source.Configs("Misc").GetInt("CudafyDeviceID", 0)

        If source.Configs("ExcelAddIn") Is Nothing Then source.AddConfig("ExcelAddIn")

        ExcelErrorHandlingMode = source.Configs("ExcelAddIn").GetInt("ExcelErrorHandlingMode", 0)
        ExcelFlashSettings = source.Configs("ExcelAddIn").GetString("ExcelFlashSettings", "")

        If source.Configs("OSInfo") Is Nothing Then source.AddConfig("OSInfo")

        CurrentPlatform = source.Configs("OSInfo").GetString("Platform")
        CurrentEnvironment = source.Configs("OSInfo").GetInt("Environment", 0)

        If source.Configs("OctaveBridge") Is Nothing Then source.AddConfig("OctaveBridge")

        OctavePath = source.Configs("OctaveBridge").GetString("OctavePath", "")
        OctaveTimeoutInMinutes = source.Configs("OctaveBridge").GetFloat("OctaveProcessTimeout", 15)

    End Sub

    Shared Sub SaveExcelSettings(Optional ByVal configfile As String = "")

        If configfile = "" Then
            configfile = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar + "dwsim.ini"
            File.Copy(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar + "default.ini", configfile, True)
        Else
            File.Copy(AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar + "excelcompat.ini", configfile, True)
        End If

        Dim source As New IniConfigSource(configfile)

        source.Configs("Misc").Set("EnableParallelProcessing", Settings.EnableParallelProcessing)
        source.Configs("Misc").Set("MaxDegreeOfParallelism", Settings.MaxDegreeOfParallelism)
        source.Configs("Misc").Set("EnableGPUProcessing", Settings.EnableGPUProcessing)
        source.Configs("Misc").Set("SelectedGPU", Settings.SelectedGPU)
        source.Configs("Misc").Set("CudafyTarget", Settings.CudafyTarget)
        source.Configs("Misc").Set("CudafyDeviceID", Settings.CudafyDeviceID)
        source.Configs("Misc").Set("UseSIMDExtensions", Settings.UseSIMDExtensions)

        If source.Configs("ExcelAddIn") Is Nothing Then source.AddConfig("ExcelAddIn")

        source.Configs("ExcelAddIn").Set("ExcelErrorHandlingMode", Settings.ExcelErrorHandlingMode)
        source.Configs("ExcelAddIn").Set("ExcelFlashSettings", Settings.ExcelFlashSettings)

        If source.Configs("OSInfo") Is Nothing Then source.AddConfig("OSInfo")

        source.Configs("OSInfo").Set("Platform", GetPlatform)
        source.Configs("OSInfo").Set("Environment", GetEnvironment)

        If source.Configs("OctaveBridge") Is Nothing Then source.AddConfig("OctaveBridge")

        source.Configs("OctaveBridge").Set("OctavePath", OctavePath)
        source.Configs("OctaveBridge").Set("OctaveProcessTimeout", OctaveTimeoutInMinutes)

        Try
            For Each spath In UserDatabases
                source.Configs("UserDatabases").Set(IO.Path.GetFileNameWithoutExtension(spath), spath)
            Next
        Catch ex As Exception
        End Try

        Try
            For Each spath In UserInteractionsDatabases
                source.Configs("UserInteractionsDatabases").Set(IO.Path.GetFileNameWithoutExtension(spath), spath)
            Next
        Catch ex As Exception
        End Try

        source.Save(configfile)

    End Sub

    Public Shared Function GetEnvironment() As Integer

        If Environment.Is64BitProcess Then
            Return 64
        Else
            Return 32
        End If

    End Function

    Public Shared Function GetPlatform() As String

        If RunningPlatform() = Platform.Windows Then
            Return "Windows"
        ElseIf RunningPlatform() = Platform.Linux Then
            Return "Linux"
        ElseIf RunningPlatform() = Platform.Mac Then
            Return "Mac"
        Else
            Return "None"
        End If

    End Function

    Public Shared Function RunningPlatform() As Platform
        Select Case Environment.OSVersion.Platform
            Case PlatformID.Unix
                ' Well, there are chances MacOSX is reported as Unix instead of MacOSX.
                ' Instead of platform check, we'll do a feature checks (Mac specific root folders)
                If Directory.Exists("/Applications") And Directory.Exists("/System") And Directory.Exists("/Users") And Directory.Exists("/Volumes") Then
                    Return Platform.Mac
                Else
                    Return Platform.Linux
                End If
            Case PlatformID.MacOSX
                Return Platform.Mac
            Case Else
                Return Platform.Windows
        End Select
    End Function

    Public Shared Function IsRunningOnMono() As Boolean
        Return Not Type.GetType("Mono.Runtime") Is Nothing
    End Function

    ''' <summary>
    ''' Where the settings file, the log and the backups live.
    '''
    ''' The documents folder is the first choice, and on Linux it is often not there: .NET reads it
    ''' from ~/.config/user-dirs.dirs, which a container, a server or a fresh account does not
    ''' have, and returns an empty string. Concatenating that put the folder at the root of the
    ''' filesystem, where nobody can write.
    ''' </summary>
    Shared Function GetConfigFileDir() As String

        Dim home = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)

        If home = "" Then home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        If home = "" Then home = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        If home = "" Then home = Path.GetTempPath()

        If Settings.RunningPlatform = Platform.Mac Then
            Return Path.Combine(home, "Documents", "DWSIM Application Data") & Path.DirectorySeparatorChar
        End If

        Return Path.Combine(home, "DWSIM Application Data") & Path.DirectorySeparatorChar

    End Function

    ''' <summary>
    ''' Turns the argument of LoadSettings and SaveSettings into a path. An empty string
    ''' means the default file; a bare name is taken from the application data folder; a
    ''' rooted path is used as it is.
    ''' </summary>
    Private Shared Function ResolveConfigFile(configfile As String) As String

        If configfile = "" Then Return Path.Combine(GetConfigFileDir(), "dwsim.ini")
        If Path.IsPathRooted(configfile) Then Return configfile

        Return Path.Combine(GetConfigFileDir(), configfile)

    End Function

    ''' <summary>
    ''' Path of the site settings file, when one exists: the same sections and keys as dwsim.ini,
    ''' laid over the user's file on every start so a classroom or a company can pin the
    ''' language, the solver mode, the inspector, the update check and so on. Looked for, in
    ''' order, at the DWSIM_SITE_INI environment variable, next to the application, in the
    ''' machine's program data folder (Windows) or /etc/dwsim (Linux and macOS).
    ''' </summary>
    Public Shared Function GetSiteSettingsFile() As String

        Dim candidates As New List(Of String)
        Dim fromEnv = Environment.GetEnvironmentVariable("DWSIM_SITE_INI")
        If Not String.IsNullOrWhiteSpace(fromEnv) Then candidates.Add(fromEnv)
        candidates.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dwsim.site.ini"))
        If Environment.OSVersion.Platform = PlatformID.Win32NT Then
            Dim programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
            If programData <> "" Then candidates.Add(Path.Combine(programData, "DWSIM", "dwsim.site.ini"))
        Else
            candidates.Add("/etc/dwsim/dwsim.site.ini")
        End If
        For Each c In candidates
            Try
                If File.Exists(c) Then Return c
            Catch ex As Exception
            End Try
        Next
        Return ""

    End Function

    ''' <summary>The site settings file in use, or an empty string; set by LoadSettings so the interfaces can say so.</summary>
    Public Shared Property SiteSettingsFile As String = ""

    ''' <summary>Copies every key of the site settings file over the user's settings, section by section.</summary>
    Private Shared Sub ApplySiteOverrides(source As IniConfigSource)

        SiteSettingsFile = ""
        Dim path = GetSiteSettingsFile()
        If path = "" Then Return
        Try
            Dim site As New IniConfigSource(path)
            For Each cfg In site.Configs.All()
                Dim target = source.Configs(cfg.Name)
                If target Is Nothing Then target = source.AddConfig(cfg.Name)
                For Each key In cfg.Keys
                    target.Set(key, cfg.Get(key))
                Next
                ' a site file that pins the language with either of its two keys pins both
                If String.Equals(cfg.Name, "Localization", StringComparison.OrdinalIgnoreCase) Then
                    If cfg.Contains("UILanguage") Then
                        target.Set("CultureInfo", cfg.Get("UILanguage"))
                    ElseIf cfg.Contains("CultureInfo") Then
                        target.Set("UILanguage", cfg.Get("CultureInfo"))
                    End If
                    ' a language that the site file pins doesn't follow the system, unless the file says so
                    If (cfg.Contains("UILanguage") OrElse cfg.Contains("CultureInfo")) AndAlso Not cfg.Contains("FollowSystemLanguage") Then
                        target.Set("FollowSystemLanguage", False)
                    End If
                End If
            Next
            SiteSettingsFile = path
        Catch ex As Exception
            ' a site file that cannot be read must not stop the program from starting
        End Try

    End Sub

    ''' <summary>
    ''' The language of the [Localization] section. This version writes the same value to UILanguage
    ''' and to CultureInfo, so that the versions that read only CultureInfo keep working. When the
    ''' two keys differ, an older version (which writes only CultureInfo) changed the language last,
    ''' and CultureInfo wins.
    ''' </summary>
    Friend Shared Function ReadUILanguage(config As IniConfig) As String
        Dim ui = If(config.Contains("UILanguage"), config.Get("UILanguage"), "")
        Dim old = If(config.Contains("CultureInfo"), config.Get("CultureInfo"), "")
        If old <> "" AndAlso old <> ui Then Return old
        If ui <> "" Then Return ui
        Return "en"
    End Function

    ''' <summary>
    ''' Whether the [Localization] section follows the language of the system. When an older version
    ''' changed the language last (the two keys differ), the user chose that language. A file without
    ''' FollowSystemLanguage comes from a version that didn't offer the choice: its English is the
    ''' language that nobody chose, and any other language was a choice.
    ''' </summary>
    Friend Shared Function ReadFollowsSystem(config As IniConfig, language As String) As Boolean
        Dim ui = If(config.Contains("UILanguage"), config.Get("UILanguage"), "")
        Dim old = If(config.Contains("CultureInfo"), config.Get("CultureInfo"), "")
        If ui <> "" AndAlso old <> "" AndAlso old <> ui Then Return False
        If config.Contains("FollowSystemLanguage") Then Return config.GetBoolean("FollowSystemLanguage", True)
        Return String.IsNullOrWhiteSpace(language) OrElse language.StartsWith("en", StringComparison.OrdinalIgnoreCase)
    End Function

    Shared Sub LoadSettings(Optional ByVal configfile As String = "")

        Dim configfiledir = GetConfigFileDir()

        If Not Directory.Exists(configfiledir) Then Directory.CreateDirectory(configfiledir)

        configfile = ResolveConfigFile(configfile)

        If Not File.Exists(configfile) Then File.WriteAllText(configfile, "")

        Dim source As New IniConfigSource(configfile)
        Dim col() As String

        ApplySiteOverrides(source)

        MostRecentFiles = New List(Of String)

        If source.Configs("RecentFiles") Is Nothing Then source.AddConfig("RecentFiles")

        With source
            col = .Configs("RecentFiles").GetValues()
            For Each Str As String In col
                MostRecentFiles.Add(Str)
            Next
        End With

        UserDatabases = New List(Of String)

        If source.Configs("UserDatabases") Is Nothing Then source.AddConfig("UserDatabases")

        With source
            col = .Configs("UserDatabases").GetValues()
            For Each Str As String In col
                UserDatabases.Add(Str)
            Next
        End With

        UserInteractionsDatabases = New List(Of String)

        If source.Configs("UserInteractionsDatabases") Is Nothing Then source.AddConfig("UserInteractionsDatabases")

        With source
            col = .Configs("UserInteractionsDatabases").GetValues()
            For Each Str As String In col
                UserInteractionsDatabases.Add(Str)
            Next
        End With

        If source.Configs("Backup") Is Nothing Then source.AddConfig("Backup")

        EnableBackupCopies = source.Configs("Backup").GetBoolean("EnableBackupCopies", True)
        BackupInterval = source.Configs("Backup").GetInt("BackupInterval", 3)

        If source.Configs("Localization") Is Nothing Then source.AddConfig("Localization")

        UILanguage = ReadUILanguage(source.Configs("Localization"))
        UILanguageFollowsSystem = ReadFollowsSystem(source.Configs("Localization"), UILanguage)

        'ChemSepDatabasePath = source.Configs("Databases").Get("ChemSepDBPath", "")
        'ReplaceComps = source.Configs("Databases").GetBoolean("ReplaceComps", True)

        If source.Configs("UserUnits") Is Nothing Then source.AddConfig("UserUnits")

        UserUnits = source.Configs("UserUnits").Get("UserUnits", "{ }")
        'ShowTips = source.Configs("Misc").GetBoolean("ShowTips", True)
        'RedirectOutput = source.Configs("Misc").GetBoolean("RedirectConsoleOutput", False)

        If source.Configs("Misc") Is Nothing Then source.AddConfig("Misc")

        EnableParallelProcessing = source.Configs("Misc").GetBoolean("EnableParallelProcessing", True)
        MaxDegreeOfParallelism = source.Configs("Misc").GetInt("MaxDegreeOfParallelism", -1)
        EnableGPUProcessing = source.Configs("Misc").GetBoolean("EnableGPUProcessing", False)
        SelectedGPU = source.Configs("Misc").Get("SelectedGPU", "")
        CudafyTarget = source.Configs("Misc").GetInt("CudafyTarget", 1)
        CudafyDeviceID = source.Configs("Misc").GetInt("CudafyDeviceID", 0)

        DebugLevel = source.Configs("Misc").GetInt("DebugLevel", 0)
        SolverMode = source.Configs("Misc").GetInt("SolverMode", 1)
        ServiceBusConnectionString = source.Configs("Misc").Get("ServiceBusConnectionString", "")
        ServerIPAddress = source.Configs("Misc").Get("ServerIPAddress", "")
        ServerPort = source.Configs("Misc").Get("ServerPort", 0)
        SolverTimeoutSeconds = source.Configs("Misc").GetInt("SolverTimeoutSeconds", 300)

        SaveExistingFile = source.Configs("Misc").GetBoolean("SaveBackupFile", True)
        MaxThreadMultiplier = source.Configs("Misc").GetInt("MaxThreadMultiplier", 8)
        UseSIMDExtensions = source.Configs("Misc").GetBoolean("UseSIMDExtensions", False)

        CurrentVersion = source.Configs("Misc").Get("CurrentVersion", "")

        InspectorEnabled = source.Configs("Misc").GetBoolean("InspectorEnabled", False)
        ClearInspectorHistoryOnNewCalculationRequest = source.Configs("Misc").GetBoolean("ClearInspectorHistoryOnNewCalculationRequest", True)

        EditorFontSize = source.Configs("Misc").GetInt("EditorFontSize", -1)

        EditorTextBoxFixedSize = source.Configs("Misc").GetBoolean("EditorTextBoxFixedSize", True)

        EditOnSelect = source.Configs("Misc").GetBoolean("EditOnSelect", True)

        CallSolverOnEditorPropertyChanged = source.Configs("Misc").GetBoolean("CallSolverOnEditorPropertyChanged", True)

        UIScalingFactor = source.Configs("Misc").GetDouble("UIScalingFactor", 0.9)

        LinuxDisplayDPI = source.Configs("Misc").GetDouble("LinuxDisplayDPI", 96.0)

        ObjectEditor = source.Configs("Misc").GetInt("ObjectEditor", 0)

        EnableCustomTouchBar = source.Configs("Misc").GetBoolean("EnableCustomTouchBar", True)

        CheckForUpdates = source.Configs("Misc").GetBoolean("CheckForUpdates", True)

        AutomaticUpdates = source.Configs("Misc").GetBoolean("AutoUpdate", True)

        'CloseFormsOnDeselecting = source.Configs("Misc").GetBoolean("CloseFormsOnDeselecting", True)

        'autom = source.Configs("Misc").GetBoolean("AutoUpdate", True)

        'DefaultEditorLocation = source.Configs("Misc").GetInt("DefaultEditorLocation", 8)
        'EnableMultipleObjectEditors = source.Configs("Misc").GetBoolean("EnableMultipleObjectEditors", True)
        'SimulationUpgradeWarning = source.Configs("Misc").GetBoolean("SimulationUpgradeWarning", True)

        HideSolidPhaseFromCAPEOPENComponents = source.Configs("Misc").GetBoolean("HideSolidPhase_COInterface", False)

        DrawingAntiAlias = source.Configs("Misc").GetBoolean("DrawingAntiAlias", True)
        SolverBreakOnException = source.Configs("Misc").GetBoolean("SolverBreakOnException", False)
        ResultsReportFontSize = source.Configs("Misc").GetInt("ResultsReportFontSize", 10)
        DarkMode = source.Configs("Misc").GetBoolean("DarkMode", False)

        PreferredSystemOfUnits = source.Configs("Misc").Get("PreferredSystemOfUnits", "SI")
        ReplaceComps = source.Configs("Misc").GetBoolean("ReplaceComps", True)
        LoadExtensionsAndPlugins = source.Configs("Misc").GetBoolean("LoadExtensionsAndPlugins", True)
        BackupFolder = source.Configs("Misc").Get("BackupFolder", "")
        UndoRedoRecalculateFlowsheet = source.Configs("Misc").GetBoolean("UndoRedoRecalculateFlowsheet", False)

        'IgnoreCompoundPropertiesOnLoad = source.Configs("Misc").GetBoolean("IgnoreCompoundConstantPropertyDatainXMLFile", False)

        If source.Configs("OctaveBridge") Is Nothing Then source.AddConfig("OctaveBridge")

        OctavePath = source.Configs("OctaveBridge").GetString("OctavePath", "")
        OctaveTimeoutInMinutes = source.Configs("OctaveBridge").GetFloat("OctaveProcessTimeout", 15)

        If source.Configs("SolidCraft") Is Nothing Then source.AddConfig("SolidCraft")

        SolidCraftPath = source.Configs("SolidCraft").GetString("SolidCraftPath", "")
        SolidCraftOptions = source.Configs("SolidCraft").GetString("SolidCraftOptions", "")

        If source.Configs("PythonBridge") Is Nothing Then source.AddConfig("PythonBridge")

        PythonPath = source.Configs("PythonBridge").GetString("PythonPath", "")
        PythonTimeoutInMinutes = source.Configs("PythonBridge").GetFloat("PythonProcessTimeout", 1)

        If source.Configs("OSInfo") Is Nothing Then source.AddConfig("OSInfo")

        CurrentPlatform = source.Configs("OSInfo").GetString("Platform", GetPlatform())
        CurrentEnvironment = source.Configs("OSInfo").GetInt("Environment", GetEnvironment())

        If source.Configs("UserUnits") Is Nothing Then source.AddConfig("UserUnits")

        UserUnits = source.Configs("UserUnits").GetString("UserUnits", "{ }")

        If source.Configs("PlatformRenderers") Is Nothing Then source.AddConfig("PlatformRenderers")

        WindowsRenderer = [Enum].Parse(WindowsRenderer.GetType(), source.Configs("PlatformRenderers").GetString("Windows", "WPF"))
        LinuxRenderer = [Enum].Parse(LinuxRenderer.GetType(), source.Configs("PlatformRenderers").GetString("Linux", "Gtk2"))
        MacOSRenderer = [Enum].Parse(MacOSRenderer.GetType(), source.Configs("PlatformRenderers").GetString("Mac", "MonoMac"))
        FlowsheetRenderer = [Enum].Parse(FlowsheetRenderer.GetType(), source.Configs("PlatformRenderers").GetString("FlowsheetRenderer", "CPU"))

    End Sub

    Shared Sub SaveSettings(Optional ByVal configfile As String = "")

        Dim configfiledir = GetConfigFileDir()

        If Not Directory.Exists(configfiledir) Then Directory.CreateDirectory(configfiledir)

        configfile = ResolveConfigFile(configfile)

        If Not File.Exists(configfile) Then File.WriteAllText(configfile, "")

        Dim source As New IniConfigSource(configfile)

        If source.Configs("RecentFiles") Is Nothing Then source.AddConfig("RecentFiles")

        For Each Str As String In MostRecentFiles
            source.Configs("RecentFiles").Set(MostRecentFiles.IndexOf(Str), Str)
        Next

        If source.Configs("UserDatabases") Is Nothing Then source.AddConfig("UserDatabases")

        For Each Str As String In UserDatabases
            source.Configs("UserDatabases").Set(UserDatabases.IndexOf(Str), Str)
        Next

        If source.Configs("UserInteractionsDatabases") Is Nothing Then source.AddConfig("UserInteractionsDatabases")

        For Each Str As String In UserInteractionsDatabases
            source.Configs("UserInteractionsDatabases").Set(UserInteractionsDatabases.IndexOf(Str), Str)
        Next

        If source.Configs("Backup") Is Nothing Then source.AddConfig("Backup")

        source.Configs("Backup").Set("EnableBackupCopies", EnableBackupCopies)
        source.Configs("Backup").Set("BackupInterval", BackupInterval)

        If source.Configs("Localization") Is Nothing Then source.AddConfig("Localization")

        source.Configs("Localization").Set("UILanguage", UILanguage)
        ' older versions read the language from CultureInfo
        source.Configs("Localization").Set("CultureInfo", UILanguage)
        source.Configs("Localization").Set("FollowSystemLanguage", UILanguageFollowsSystem)

        'source.Configs("Databases").Set("ChemSepDBPath", ChemSepDatabasePath)
        'source.Configs("Databases").Set("ReplaceComps", ReplaceComps)

        'source.Configs("Misc").Set("ShowTips", ShowTips)
        'source.Configs("Misc").Set("RedirectConsoleOutput", RedirectOutput)

        If source.Configs("Misc") Is Nothing Then source.AddConfig("Misc")

        source.Configs("Misc").Set("Misc", CultureInfo)

        source.Configs("Misc").Set("EnableParallelProcessing", EnableParallelProcessing)
        source.Configs("Misc").Set("MaxDegreeOfParallelism", MaxDegreeOfParallelism)
        source.Configs("Misc").Set("EnableGPUProcessing", EnableGPUProcessing)
        source.Configs("Misc").Set("SelectedGPU", SelectedGPU)
        source.Configs("Misc").Set("CudafyTarget", CudafyTarget)
        source.Configs("Misc").Set("CudafyDeviceID", CudafyDeviceID)

        source.Configs("Misc").Set("DebugLevel", DebugLevel)
        source.Configs("Misc").Set("SolverMode", SolverMode)
        source.Configs("Misc").Set("ServiceBusConnectionString", ServiceBusConnectionString)
        source.Configs("Misc").Set("ServerIPAddress", ServerIPAddress)
        source.Configs("Misc").Set("ServerPort", ServerPort)
        source.Configs("Misc").Set("SolverTimeoutSeconds", SolverTimeoutSeconds)
        source.Configs("Misc").Set("SaveBackupFile", SaveExistingFile)
        source.Configs("Misc").Set("MaxThreadMultiplier", MaxThreadMultiplier)
        source.Configs("Misc").Set("UseSIMDExtensions", UseSIMDExtensions)

        source.Configs("Misc").Set("CurrentVersion", CurrentVersion)

        source.Configs("Misc").Set("InspectorEnabled", InspectorEnabled)
        source.Configs("Misc").Set("ClearInspectorHistoryOnNewCalculationRequest", ClearInspectorHistoryOnNewCalculationRequest)

        source.Configs("Misc").Set("EditorFontSize", EditorFontSize)
        source.Configs("Misc").Set("EditorTextBoxFixedSize", EditorTextBoxFixedSize)
        source.Configs("Misc").Set("EditOnSelect", EditOnSelect)
        source.Configs("Misc").Set("CallSolverOnEditorPropertyChanged", CallSolverOnEditorPropertyChanged)

        source.Configs("Misc").Set("UIScalingFactor", UIScalingFactor)

        source.Configs("Misc").Set("LinuxDisplayDPI", LinuxDisplayDPI)

        source.Configs("Misc").Set("ObjectEditor", ObjectEditor)

        source.Configs("Misc").Set("EnableCustomTouchBar", EnableCustomTouchBar)

        source.Configs("Misc").Set("CheckForUpdates", CheckForUpdates)

        source.Configs("Misc").Set("HideSolidPhase_COInterface", HideSolidPhaseFromCAPEOPENComponents)
        source.Configs("Misc").Set("DrawingAntiAlias", DrawingAntiAlias)
        source.Configs("Misc").Set("SolverBreakOnException", SolverBreakOnException)
        source.Configs("Misc").Set("ResultsReportFontSize", ResultsReportFontSize)
        source.Configs("Misc").Set("DarkMode", DarkMode)

        source.Configs("Misc").Set("PreferredSystemOfUnits", PreferredSystemOfUnits)
        source.Configs("Misc").Set("ReplaceComps", ReplaceComps)
        source.Configs("Misc").Set("LoadExtensionsAndPlugins", LoadExtensionsAndPlugins)
        source.Configs("Misc").Set("BackupFolder", BackupFolder)
        source.Configs("Misc").Set("UndoRedoRecalculateFlowsheet", UndoRedoRecalculateFlowsheet)

        'source.Configs("Misc").Set("CloseFormsOnDeselecting", CloseFormsOnDeselecting)
        source.Configs("Misc").Set("AutoUpdate", AutomaticUpdates)

        'source.Configs("Misc").Set("DefaultEditorLocation", DefaultEditorLocation)
        'source.Configs("Misc").Set("EnableMultipleObjectEditors", EnableMultipleObjectEditors)
        'source.Configs("Misc").Set("SimulationUpgradeWarning", SimulationUpgradeWarning)

        'source.Configs("Misc").Set("HideSolidPhase_COInterface", HideSolidPhase_CO)
        'source.Configs("Misc").Set("IgnoreCompoundConstantPropertyDatainXMLFile", IgnoreCompoundPropertiesOnLoad)

        If source.Configs("OctaveBridge") Is Nothing Then source.AddConfig("OctaveBridge")

        source.Configs("OctaveBridge").Set("OctavePath", OctavePath)
        source.Configs("OctaveBridge").Set("OctaveProcessTimeout", OctaveTimeoutInMinutes)

        If source.Configs("SolidCraft") Is Nothing Then source.AddConfig("SolidCraft")

        source.Configs("SolidCraft").Set("SolidCraftPath", SolidCraftPath)
        source.Configs("SolidCraft").Set("SolidCraftOptions", SolidCraftOptions)

        If source.Configs("PythonBridge") Is Nothing Then source.AddConfig("PythonBridge")

        source.Configs("PythonBridge").Set("PythonPath", PythonPath)
        source.Configs("PythonBridge").Set("PythonProcessTimeout", PythonTimeoutInMinutes)

        If source.Configs("OSInfo") Is Nothing Then source.AddConfig("OSInfo")

        source.Configs("OSInfo").Set("Platform", CurrentPlatform)
        source.Configs("OSInfo").Set("Environment", CurrentEnvironment)

        If source.Configs("UserUnits") Is Nothing Then source.AddConfig("UserUnits")

        source.Configs("UserUnits").Set("UserUnits", UserUnits)

        If source.Configs("PlatformRenderers") Is Nothing Then source.AddConfig("PlatformRenderers")

        source.Configs("PlatformRenderers").Set("Windows", WindowsRenderer)
        source.Configs("PlatformRenderers").Set("Linux", LinuxRenderer)
        source.Configs("PlatformRenderers").Set("Mac", MacOSRenderer)
        source.Configs("PlatformRenderers").Set("FlowsheetRenderer", FlowsheetRenderer)

        source.Save()

    End Sub

End Class


