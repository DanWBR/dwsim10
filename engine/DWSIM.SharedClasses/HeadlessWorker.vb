Imports System.IO
Imports System.Reflection

''' <summary>
''' Lets an extension run work in a second DWSIM process without any window: a forecast that must run its
''' own dynamic simulation next to the one the user is running, for instance. The extension starts this
''' same executable with DWSIM_HEADLESS_WORKER set to "assembly path|type name|method name" and
''' DWSIM_HEADLESS_WORKER_ARG to the method's argument; the application calls <see cref="TryRun"/> first
''' thing at startup, which runs the method (Public Shared, taking a String, returning an Integer) and
''' tells the caller to exit with that code instead of opening the interface. A class, not a module: a
''' module's members would be visible in the whole namespace, where VB code uses 'variable' as a name.
''' </summary>
Public NotInheritable Class HeadlessWorker

    Public Const Variable As String = "DWSIM_HEADLESS_WORKER"
    Public Const ArgumentVariable As String = "DWSIM_HEADLESS_WORKER_ARG"

    ''' <summary>True when this process was started as a worker; the work has then run and <paramref name="exitCode"/> holds its result.</summary>
    Public Shared Function TryRun(ByRef exitCode As Integer) As Boolean
        Dim spec = Environment.GetEnvironmentVariable(Variable)
        If String.IsNullOrWhiteSpace(spec) Then Return False
        Dim parts = spec.Split("|"c)
        If parts.Length <> 3 Then
            Console.Error.WriteLine("DWSIM_HEADLESS_WORKER must be 'assembly path|type name|method name'.")
            exitCode = 2
            Return True
        End If
        Try
            Dim asmPath = parts(0).Trim()
            Dim folder = Path.GetDirectoryName(asmPath)
            ' the extension's own dependencies sit next to it
            AddHandler AppDomain.CurrentDomain.AssemblyResolve,
                Function(sender, e)
                    Dim candidate = Path.Combine(folder, New AssemblyName(e.Name).Name & ".dll")
                    If File.Exists(candidate) Then Return Assembly.LoadFrom(candidate)
                    Return Nothing
                End Function
            Dim asm = Assembly.LoadFrom(asmPath)
            Dim t = asm.GetType(parts(1).Trim(), True)
            Dim m = t.GetMethod(parts(2).Trim(), BindingFlags.Public Or BindingFlags.Static, Nothing, {GetType(String)}, Nothing)
            If m Is Nothing Then Throw New MissingMethodException(parts(1), parts(2))
            Dim result = m.Invoke(Nothing, {If(Environment.GetEnvironmentVariable(ArgumentVariable), "")})
            exitCode = If(TypeOf result Is Integer, CInt(result), 0)
        Catch ex As Exception
            Console.Error.WriteLine("The worker failed: " & ex.GetBaseException().ToString())
            exitCode = 1
        End Try
        Return True
    End Function

End Class
