Option Strict On
Imports System.IO
Imports System.IO.Pipes
Imports System.Linq
Imports System.Security.Principal
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

Namespace FileLeap

    Public Module Program

        <STAThread>
        Public Function Main(args As String()) As Integer
            Dim first As String = If(args.Length > 0, args(0), "")
            If first = "--allow-firewall" Then Return Shell.AllowFirewall()
            If first = "--self-update" Then Return UpdateNow()
            AddHandler AppDomain.CurrentDomain.UnhandledException, Sub(s, e) Log.Write("Unhandled", TryCast(e.ExceptionObject, Exception))
            AddHandler TaskScheduler.UnobservedTaskException, Sub(s, e) e.SetObserved()
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2)
            Application.EnableVisualStyles()
            Application.SetCompatibleTextRenderingDefault(False)
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException)
            If first = "--screenshots" Then
                AddHandler Application.ThreadException, Sub(s, e) Checks.Fail(e.Exception)
                Return Checks.Screenshots(args(1))
            End If
            If first = "--selftest" Then Return Checks.SelfTest(args(1))
            AddHandler Application.ThreadException, Sub(s, e) ShowError(e.Exception)

            Dim files As String() = If(first = "--send", args.Skip(1).ToArray(), {})
            Dim isFirst As Boolean
            Using one As New Mutex(True, "Local\FileLeap", isFirst)
                If Not isFirst Then
                    If first = "--from-explorer" Then Return 0        ' the open copy answers Explorer itself
                    PassOn(files)
                    Return 0
                End If
                Lang.Use(AppSettings.Current.Language)
                Log.Write("FileLeap " & Updater.CurrentVersion().ToString(3) & " started")
                If AppSettings.Current.SaveFolder = "" Then
                    Using w As New WelcomeForm(AppSettings.Current)
                        If w.ShowDialog() <> DialogResult.OK Then Return 0
                    End Using
                End If
                Incoming.Sweep(AppSettings.Current.SaveFolder)
                Shell.Refresh(AppSettings.Current.SendToMenu)
                Dim anchor As New Control()
                Dim h As IntPtr = anchor.Handle
                Dim c As New Center(anchor, AppSettings.Current, Center.DeviceKey())
                c.Node.Start()
                Dim f As New MainForm(c) With {.StartHidden = first = "--tray" OrElse first = "--from-explorer"}
                Dim t As New Thread(Sub() ListenForOthers(anchor, f)) With {.IsBackground = True}
                t.Start()
                RightClick.Listen(Sub(p) SafeBeginInvoke(anchor, Sub() f.SendFromMenu(p)))
                If files.Length > 0 Then anchor.BeginInvoke(Sub() f.SendFromMenu(files))
                Application.Run(f)
                Thread.Sleep(If(c.Transfers.Any(Function(x) x.State = TransferState.Cancelled), 600, 0))        ' "cancel" goes out
                c.Node.Dispose()
                GC.KeepAlive(one)
            End Using
            Environment.Exit(0)
            Return 0
        End Function

        Private Function PipeName() As String
            Return "FileLeap-" & WindowsIdentity.GetCurrent().User.Value & "-" & Process.GetCurrentProcess().SessionId
        End Function

        ''' <summary>FileLeap is already open: gives it the files, or asks it to come to the front.</summary>
        Private Sub PassOn(files As String())
            Try
                Using p As New NamedPipeClientStream(".", PipeName(), PipeDirection.Out, PipeOptions.CurrentUserOnly)
                    p.Connect(4000)
                    Dim b As Byte() = Encoding.UTF8.GetBytes(String.Join(vbLf, files))
                    p.Write(b, 0, b.Length)
                End Using
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is TimeoutException OrElse TypeOf ex Is UnauthorizedAccessException
                Log.Write("The open FileLeap didn't answer", ex)
            End Try
        End Sub

        Private Sub ListenForOthers(anchor As Control, f As MainForm)
            While True
                Try
                    Using p As New NamedPipeServerStream(PipeName(), PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly)
                        p.WaitForConnection()
                        Using r As New StreamReader(p, Encoding.UTF8)
                            Dim files As String() = r.ReadToEnd().Split({ChrW(10)}, StringSplitOptions.RemoveEmptyEntries)
                            SafeBeginInvoke(anchor, Sub() If files.Length > 0 Then f.SendFromMenu(files) Else f.ShowUp())
                        End Using
                    End Using
                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                    Thread.Sleep(1000)
                End Try
            End While
        End Sub

        ''' <summary>The same steps as the Update button, for the update test on GitHub.</summary>
        Private Function UpdateNow() As Integer
            Try
                Dim v As Version = Updater.NewerAsync().GetAwaiter().GetResult()
                If v Is Nothing Then Return 2
                Updater.LaunchSwap(Updater.PrepareAsync(v, Nothing).GetAwaiter().GetResult(), False)
                Return 0
            Catch ex As Exception
                Log.Write("Update failed", ex)
                Return 3
            End Try
        End Function

        Private _shown As Boolean
        Private Sub ShowError(ex As Exception)
            Log.Write("Error: " & ex.ToString())
            If _shown Then Return
            _shown = True
            MessageBox.Show(L("Something went wrong: ", "Κάτι πήγε στραβά: ") & ex.Message, "FileLeap", MessageBoxButtons.OK, MessageBoxIcon.Error)
            _shown = False
        End Sub
    End Module

End Namespace
