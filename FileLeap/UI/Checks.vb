Option Strict On
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Threading
Imports System.Windows.Forms

Namespace FileLeap

    ''' <summary>Checks that run on GitHub's Windows machine: pictures of every window, and a real transfer between two copies.</summary>
    Public Module Checks

        Public Sub Fail(ex As Exception)
            Log.Write("Check failed: " & ex.ToString())
            Environment.Exit(3)
        End Sub

        Private Sub Pump(ms As Integer)
            Dim until As Long = Environment.TickCount64 + ms
            Do
                Application.DoEvents()
                Thread.Sleep(10)
            Loop While Environment.TickCount64 < until
        End Sub

        Private Function Sample(folder As String, phones As Boolean) As Center
            Dim s As AppSettings = AppSettings.Load(Path.Combine(folder, Guid.NewGuid().ToString("N") & ".json"))
            s.Name = L("Home PC", "Υπολογιστής σπιτιού")
            s.SaveFolder = "D:\" & L("From my phone", "Από το κινητό")
            If phones Then
                s.Peers.Add(New Peer With {.Id = New String("a"c, 64), .Name = L("My phone", "Το κινητό μου"), .Kind = "android"})
                s.Peers.Add(New Peer With {.Id = New String("b"c, 64), .Name = "Tablet", .Kind = "android"})
                s.Peers.Add(New Peer With {.Id = New String("c"c, 64), .Name = "Laptop", .Kind = "windows"})
            End If
            Dim anchor As New Control()
            Dim h As IntPtr = anchor.Handle
            Return New Center(anchor, s, Identity.Create())
        End Function

        Private Sub AddSamples(c As Center)
            Dim p As Peer = c.Settings.Peers(0)
            Dim add = Sub(out As Boolean, title As String, files As Integer, total As Long, done As Long, st As TransferState, err As String)
                          Dim t As New Transfer("", out, p) With {.Title = title, .Files = files, .Total = total, .Done = done, .ResultPath = If(out, "", "D:\x")}
                          If st = TransferState.Running Then t.Speed = 41000000
                          t.State = st
                          t.Error = err
                          c.Transfers.Add(t)
                      End Sub
            add(True, L("Holiday video.mp4", "Βίντεο διακοπών.mp4"), 1, 2400000000, 1010000000, TransferState.Running, "")
            add(False, L("Photos August", "Φωτογραφίες Αύγουστος"), 214, 1300000000, 1300000000, TransferState.Done, "")
            add(True, L("Invoice.pdf", "Τιμολόγιο.pdf"), 1, 210000, 0, TransferState.Failed, "offline")
        End Sub

        Public Function Screenshots(folder As String) As Integer
            Dim data As String = Path.Combine(folder, "data")
            AppPaths.OverrideFolder = data
            For Each g In {"en", "el"}
                Lang.Use(g)
                Dim full As Center = Sample(data, True), empty As Center = Sample(data, False)
                AddSamples(full)
                Dim ready As New HashSet(Of String) From {full.Settings.Peers(0).Id, full.Settings.Peers(2).Id}
                Dim forms As New List(Of (Name As String, Make As Func(Of Form))) From {
                    ("main", Function()
                                 Dim f As New MainForm(full)
                                 f.PretendOnline(Function(p) ready.Contains(p.Id))
                                 f.PretendUpdate(Nothing)
                                 Return f
                             End Function),
                    ("main-update", Function()
                                        Dim f As New MainForm(full)
                                        f.PretendUpdate(New Version(1, 1, 0))
                                        f.Size = f.MinimumSize
                                        Return f
                                    End Function),
                    ("main-empty", Function()
                                       Dim f As New MainForm(empty)
                                       f.PretendUpdate(Nothing)
                                       Return f
                                   End Function),
                    ("welcome", Function() New WelcomeForm(empty.Settings)),
                    ("settings", Function() New SettingsForm(full)),
                    ("add", Function() New AddDeviceForm(full)),
                    ("add-install", Function() New AddDeviceForm(full, True)),
                    ("code", Function() QuestionForm.Code(full.Settings.Peers(0).Name, "482 913")),
                    ("receive", Function() QuestionForm.Receive(full.Settings.Peers(0).Name, L("Holiday photos", "Φωτογραφίες διακοπών"), 36, 180000000)),
                    ("pick", Function() New PickDeviceForm(full, 1))}
                Directory.CreateDirectory(Path.Combine(folder, g))
                For Each x In forms
                    Using f As Form = x.Make()
                        f.StartPosition = FormStartPosition.Manual
                        f.Location = New Point(0, 0)
                        f.Show()
                        f.Activate()
                        Pump(500)
                        Using b As New Bitmap(f.ClientSize.Width, f.ClientSize.Height)
                            Using gr As Graphics = Graphics.FromImage(b)
                                gr.CopyFromScreen(f.PointToScreen(Point.Empty), Point.Empty, b.Size)
                            End Using
                            b.Save(Path.Combine(folder, g, x.Name & ".png"), ImageFormat.Png)
                        End Using
                        f.Hide()
                    End Using
                    Pump(50)
                Next
            Next
            Return 0
        End Function

        ''' <summary>Two copies of the engine on this PC: pairing by QR text, files both ways, the key on disk, the Windows entries.</summary>
        Public Function SelfTest(folder As String) As Integer
            Try
                AppPaths.OverrideFolder = Path.Combine(folder, "data")
                Lan.AllowLoopback = True
                Dim id As Identity = Center.DeviceKey()
                Need(Center.DeviceKey().Id = id.Id, "the device key is kept")
                Need(Not File.ReadAllBytes(Path.Combine(AppPaths.DataFolder(), "key.dat")).AsSpan().IndexOf({CByte(&H2A), CByte(&H86), CByte(&H48), CByte(&HCE)}) >= 0, "the device key is encrypted")
                Dim nodes As New List(Of Node)
                For i As Integer = 0 To 1
                    Dim s As AppSettings = AppSettings.Load(Path.Combine(folder, "s" & i & ".json"))
                    s.SaveFolder = Path.Combine(folder, "in" & i)
                    Dim n As New Node(If(i = 0, id, Identity.Create()), s, Nothing, udpPort:=47001 + i)
                    n.Start()
                    nodes.Add(n)
                Next
                nodes(0).Settings.Peers.Add(New Peer With {.Id = nodes(1).Me_.Id, .Name = "1", .Ip = "127.0.0.1", .Port = nodes(1).Port})
                nodes(1).Settings.Peers.Add(New Peer With {.Id = nodes(0).Me_.Id, .Name = "0", .Ip = "127.0.0.1", .Port = nodes(0).Port})
                Directory.CreateDirectory(Path.Combine(folder, "out"))
                Dim big As String = Path.Combine(folder, "out", "tool.exe")
                File.WriteAllBytes(big, RandomNumberGenerator.GetBytes(300000000))
                For i As Integer = 0 To 1
                    Dim t0 As Long = Environment.TickCount64
                    Dim t As Transfer = nodes(i).Send(nodes(i).Settings.Peers(0), {big})
                    While Not t.IsOver
                        Thread.Sleep(20)
                    End While
                    Need(t.State = TransferState.Done, "a file arrives (" & t.Error & "), " & (Environment.TickCount64 - t0) & " ms")
                    Dim got As String = Path.Combine(folder, "in" & (1 - i), "tool.exe")
                    Need(File.ReadAllBytes(got).AsSpan().SequenceEqual(File.ReadAllBytes(big)), "it is the same file")
                    Need(File.ReadAllText(got & ":Zone.Identifier").Contains("ZoneId=3"), "Windows will ask before it runs")
                Next
                QrStaysValid(folder)
                Dim was As Boolean = Shell.StartWithWindows
                Shell.StartWithWindows = True
                Need(Shell.StartWithWindows, "start with Windows on")
                Shell.StartWithWindows = False
                Need(Not Shell.StartWithWindows, "start with Windows off")
                Shell.StartWithWindows = was
                Shell.SetSendTo(True)
                Need(File.Exists(Shell.SendToFile()), "right-click > Send to")
                Shell.SetMenus(True)
                Need(RightClick.IsOn, "right-click command")
                Shell.SetMenus(False)
                Need(Not RightClick.IsOn, "right-click command removed")
                Need(Not File.Exists(Shell.SendToFile()), "removed again")
                Need(Shell.AllowFirewall() = 0 AndAlso Shell.Firewall() = Shell.FirewallState.Allowed, "firewall rule")
                Return 0
            Catch ex As Exception
                Log.Write("Check failed: " & ex.ToString())
                Return 3
            End Try
        End Function

        ''' <summary>A phone that is also in Add device is heard every few seconds: the QR code on the screen must stay valid meanwhile.</summary>
        Private Sub QrStaysValid(folder As String)
            Dim anchor As New Control()
            Dim h As IntPtr = anchor.Handle
            Dim c As New Center(anchor, AppSettings.Load(Path.Combine(folder, "qr.json")), Identity.Create(), 47010)
            c.Node.Start()
            Dim phone As New Node(Identity.Create(), AppSettings.Load(Path.Combine(folder, "phone.json")), Nothing, "android", 47011)
            phone.Start()
            Using f As New AddDeviceForm(c), u As New System.Net.Sockets.UdpClient()
                f.Show()
                Dim shown As String = f.QrText
                Dim o As New System.Text.Json.Nodes.JsonObject()
                o("fl") = 1
                o("t") = "r"
                o("i") = phone.Me_.Id.Substring(0, 32)
                o("p") = phone.Port
                o("n") = "Phone"
                o("k") = "android"
                Dim hello As Byte() = System.Text.Encoding.UTF8.GetBytes(o.ToJsonString())
                For i As Integer = 1 To 5
                    u.Send(hello, hello.Length, "127.0.0.1", 47010)
                    Pump(300)
                Next
                Need(c.Node.NearbyList().Count = 1, "the phone is seen nearby")
                Need(f.QrText = shown, "the QR code stays the same while a phone is nearby")
                Dim err As String = PairOn(phone, shown)
                Need(err = "" AndAlso c.Settings.Peers.Count = 1, "the code on the screen connects the phone (" & err & ")")
            End Using
            Using f As New AddDeviceForm(c)
                f.Show()
                Dim first As String = f.QrText
                Need(PairOn(phone, Spoil(first)) = "token", "a wrong secret is refused")
                Need(f.QrText <> first, "and the window shows a new code")
            End Using
            phone.Dispose()
            c.Node.Dispose()
        End Sub

        Private Function PairOn(phone As Node, code As String) As String
            Dim err As String = ""
            Dim t As New Thread(Sub()
                                    Try
                                        phone.PairWithQr(code)
                                    Catch ex As Exception
                                        err = ex.Message
                                    End Try
                                End Sub)
            t.Start()
            While t.IsAlive
                Pump(50)
            End While
            Pump(500)
            Return err
        End Function

        ''' <summary>The same code with another secret.</summary>
        Private Function Spoil(code As String) As String
            Dim p As String = code.Substring(10).Replace("-"c, "+"c).Replace("_"c, "/"c)
            Dim o = System.Text.Json.Nodes.JsonNode.Parse(Convert.FromBase64String(p.PadRight(((p.Length + 3) \ 4) * 4, "="c)))
            o("k") = Convert.ToBase64String(New Byte(15) {})
            Return "FILELEAP1:" & Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(o.ToJsonString()))
        End Function

        Private Sub Need(ok As Boolean, what As String)
            Log.Write(If(ok, "ok: ", "FAILED: ") & what)
            If Not ok Then Throw New InvalidOperationException(what)
        End Sub
    End Module

End Namespace
