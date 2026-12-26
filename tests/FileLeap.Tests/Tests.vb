Option Strict On
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Net.Sockets
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json.Nodes
Imports System.Threading
Imports System.Threading.Tasks
Imports FileLeap
Imports Xunit

<Assembly: CollectionBehavior(DisableTestParallelization:=True)>

Public Class Answers
    Implements IQuestions
    Public Yes As Boolean = True
    Public Code As String = ""
    Public Asked As Integer
    Public Function SameCode(name As String, code_ As String, [stop] As CancellationToken) As Boolean Implements IQuestions.SameCode
        Code = code_
        Return Yes
    End Function
    Public Function Receive(name As String, title As String, files As Integer, bytes As Long, [stop] As CancellationToken) As Boolean Implements IQuestions.Receive
        Asked += 1
        Return Yes
    End Function
End Class

''' <summary>A connection that is cut after a number of bytes, to test what happens when Wi-Fi drops.</summary>
Public Class CuttingProxy
    Implements IDisposable
    Private ReadOnly _l As New TcpListener(IPAddress.Loopback, 0)
    Private ReadOnly _target As Integer
    Private _left As Long
    Public Cuts As Integer
    Public Flip As Boolean
    Public ReadOnly Property Port As Integer
        Get
            Return DirectCast(_l.LocalEndpoint, IPEndPoint).Port
        End Get
    End Property
    Public Sub New(target As Integer, cutAfter As Long)
        _target = target
        _left = cutAfter
        _l.Start()
        Call New Thread(AddressOf Accept) With {.IsBackground = True}.Start()
    End Sub
    Private Sub Accept()
        Try
            While True
                Dim a As TcpClient = _l.AcceptTcpClient(), b As New TcpClient("127.0.0.1", _target)
                Call New Thread(Sub() Pump(a, b, True)) With {.IsBackground = True}.Start()
                Call New Thread(Sub() Pump(b, a, False)) With {.IsBackground = True}.Start()
            End While
        Catch
        End Try
    End Sub
    Private Sub Pump(a As TcpClient, b As TcpClient, counted As Boolean)
        Dim buf(16383) As Byte
        Try
            While True
                Dim n As Integer = a.GetStream().Read(buf, 0, buf.Length)
                If n <= 0 Then Exit While
                If counted AndAlso _left > 0 Then
                    _left -= n
                    If _left <= 0 Then
                        Cuts += 1
                        If Not Flip Then Exit While
                        buf(n \ 2) = CByte(buf(n \ 2) Xor 1)
                    End If
                End If
                b.GetStream().Write(buf, 0, n)
            End While
        Catch
        End Try
        a.Close()
        b.Close()
    End Sub
    Public Sub Dispose() Implements IDisposable.Dispose
        _l.Stop()
    End Sub
End Class

Public Class Tests
    Implements IDisposable

    Private ReadOnly _dir As String = Path.Combine(Path.GetTempPath(), "fl-" & Guid.NewGuid().ToString("N"))
    Private ReadOnly _nodes As New List(Of Node)
    Private Shared _udp As Integer = 46100

    Public Sub New()
        Directory.CreateDirectory(_dir)
        AppPaths.OverrideFolder = _dir
        Lan.AllowLoopback = True
        _udp += 1
    End Sub
    Public Sub Dispose() Implements IDisposable.Dispose
        For Each n In _nodes
            n.Dispose()
        Next
        Try
            Directory.Delete(_dir, True)
        Catch
        End Try
    End Sub

    Private Function Make(name As String, Optional ByRef a As Answers = Nothing) As Node
        Dim s As AppSettings = AppSettings.Load(Path.Combine(_dir, name & ".json"))
        s.Name = name
        s.SaveFolder = Path.Combine(_dir, "in-" & name)
        a = New Answers()
        _udp += 1
        Dim n As New Node(Identity.Create(), s, a, udpPort:=_udp)
        n.Start()
        _nodes.Add(n)
        Return n
    End Function

    Private Shared Sub Know(a As Node, b As Node)
        a.Settings.Peers.Add(New Peer With {.Id = b.Me_.Id, .Name = b.Settings.Name, .Ip = "127.0.0.1", .Port = b.Port})
        b.Settings.Peers.Add(New Peer With {.Id = a.Me_.Id, .Name = a.Settings.Name, .Ip = "127.0.0.1", .Port = a.Port})
    End Sub

    Private Shared Sub Wait(what As String, f As Func(Of Boolean), Optional seconds As Integer = 40)
        For i As Integer = 0 To seconds * 50
            If f() Then Return
            Thread.Sleep(20)
        Next
        Assert.Fail("Waited too long: " & what)
    End Sub

    Private Function Sample(name As String, size As Integer) As String
        Dim p As String = Path.Combine(_dir, "out", name)
        Directory.CreateDirectory(Path.GetDirectoryName(p))
        File.WriteAllBytes(p, RandomNumberGenerator.GetBytes(size))
        Return p
    End Function

    Private Shared Function Same(a As String, b As String) As Boolean
        Return File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b))
    End Function

    Private Function Pair() As (A As TcpClient, B As TcpClient)
        Dim l As New TcpListener(IPAddress.Loopback, 0)
        l.Start()
        Dim a As New TcpClient("127.0.0.1", DirectCast(l.LocalEndpoint, IPEndPoint).Port)
        Dim b As TcpClient = l.AcceptTcpClient()
        l.Stop()
        Return (a, b)
    End Function

    <Fact>
    Public Sub Handshake_gives_the_same_code_and_the_right_identities()
        Dim i1 = Identity.Create(), i2 = Identity.Create()
        Dim c = Pair()
        Dim t = Task.Run(Function() SecureChannel.Open(c.B, False, i2, Nothing))
        Dim x = SecureChannel.Open(c.A, True, i1, i2.Id)
        Dim y = t.Result
        Assert.Equal(x.Code, y.Code)
        Assert.Matches("^\d{3} \d{3}$", x.Code)
        Assert.Equal(i2.Id, x.PeerId)
        Assert.Equal(i1.Id, y.PeerId)
    End Sub

    <Fact>
    Public Sub Wrong_device_is_refused()
        Dim c = Pair()
        Dim t = Task.Run(Sub()
                             Try
                                 SecureChannel.Open(c.B, False, Identity.Create(), Nothing)
                             Catch
                             End Try
                         End Sub)
        Dim ex = Assert.Throws(Of ProtocolException)(Sub() SecureChannel.Open(c.A, True, Identity.Create(), Identity.Create().Id))
        Assert.Equal("identity", ex.Code)
        t.Wait()
    End Sub

    <Fact>
    Public Sub Points_off_the_curve_are_refused()
        Dim good As Byte() = Identity.Create().PublicKey
        Curve.FromRaw(good)
        good(64) = CByte(good(64) Xor 1)
        Assert.Throws(Of ProtocolException)(Sub() Curve.FromRaw(good))
        Assert.Throws(Of ProtocolException)(Sub() Curve.FromRaw(New Byte(64) {}))
    End Sub

    <Theory>
    <InlineData("../../evil.exe")>
    <InlineData("a/../b")>
    <InlineData("/etc/passwd")>
    <InlineData("a//b")>
    <InlineData(".")>
    <InlineData("")>
    Public Sub Paths_that_leave_the_folder_are_refused(p As String)
        Assert.Null(Names.SafeParts(p))
    End Sub

    <Fact>
    Public Sub Names_are_made_safe()
        Assert.Equal("C__Windows_x", Names.SafeName("C:\Windows\x"))
        Assert.Equal("a.txt_hidden.exe", Names.SafeName("a.txt:hidden.exe"))
        Assert.Equal("_CON.txt", Names.SafeName("CON.txt"))
        Assert.Equal("_com1", Names.SafeName("com1"))
        Assert.Equal("_LPT³.x", Names.SafeName("LPT³.x"))
        Assert.Equal("x", Names.SafeName("x. . "))
        Assert.Equal("photogpj.exe", Names.SafeName("photo" & ChrW(&H202E) & "gpj.exe"))
        Assert.Equal("_", Names.SafeName(vbCrLf))
        Assert.Equal("Φωτογραφία 🙂.jpg", Names.SafeName("Φωτογραφία 🙂.jpg"))
        Assert.EndsWith(".jpg", Names.SafeName(New String("α"c, 400) & ".jpg"))
        Assert.True(Names.SafeName(New String("α"c, 400) & ".jpg").Length <= 200)
        Assert.Equal("Maria", Names.DeviceName("Maria" & vbLf & ChrW(&H202E)))
        Assert.True(Names.CanRunCode("a.EXE"))
        Assert.False(Names.CanRunCode("a.jpg"))
    End Sub

    <Fact>
    Public Sub Only_local_addresses()
        For Each a In {"192.168.1.5", "10.1.2.3", "172.16.0.9", "172.31.0.9", "169.254.3.3"}
            Assert.True(Lan.IsLocal(a), a)
        Next
        For Each a In {"8.8.8.8", "172.32.0.1", "0.0.0.0", "224.0.0.1", "not an ip", "2001:db8::1"}
            Assert.False(Lan.IsLocal(a), a)
        Next
    End Sub

    <Fact>
    Public Sub Files_and_folders_arrive()
        Dim a = Make("A"), b = Make("B")
        Know(a, b)
        Dim one = Sample("big video.mp4", 9000000), empty = Sample("nothing.txt", 0)
        Sample("Διακοπές/a.jpg", 50000)
        Sample("Διακοπές/sub/b.jpg", 70000)
        Directory.CreateDirectory(Path.Combine(_dir, "out", "Διακοπές", "άδειος"))
        Directory.CreateDirectory(Path.Combine(b.Settings.SaveFolder, "Διακοπές"))         ' already there: must not be mixed
        File.SetLastWriteTimeUtc(one, New DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc))
        Dim got As Transfer = Nothing
        AddHandler b.TransferAdded, Sub(x) got = x
        Dim t = a.Send(a.Settings.Peers(0), {one, empty, Path.Combine(_dir, "out", "Διακοπές")})
        Wait("done", Function() t.IsOver)
        Assert.Equal("", t.Error)
        Assert.Equal(TransferState.Done, t.State)
        Dim inn As String = b.Settings.SaveFolder
        Assert.True(Same(one, Path.Combine(inn, "big video.mp4")))
        Assert.Equal(New DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc), File.GetLastWriteTimeUtc(Path.Combine(inn, "big video.mp4")))
        Assert.Equal(0L, New FileInfo(Path.Combine(inn, "nothing.txt")).Length)
        Assert.True(Same(Path.Combine(_dir, "out", "Διακοπές", "sub", "b.jpg"), Path.Combine(inn, "Διακοπές (2)", "sub", "b.jpg")))
        Assert.True(Directory.Exists(Path.Combine(inn, "Διακοπές (2)", "άδειος")))
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(inn, "Διακοπές")))
        Wait("parts gone", Function() Not Directory.Exists(Path.Combine(inn, Incoming.TempName)))
        Assert.Equal(TransferState.Done, got.State)
        Assert.Equal(inn, got.ResultPath)
        ' the same file again gets a new name
        Dim t2 = a.Send(a.Settings.Peers(0), {one})
        Wait("second", Function() t2.IsOver)
        Assert.True(File.Exists(Path.Combine(inn, "big video (2).mp4")))
    End Sub

    <Theory>
    <InlineData(False)>
    <InlineData(True)>
    Public Sub A_lost_or_damaged_connection_continues(flip As Boolean)
        Dim a = Make("A"), b = Make("B")
        Know(a, b)
        Dim one = Sample("small.bin", 100000), two = Sample("large.bin", 30000000)
        Using px As New CuttingProxy(b.Port, 12000000) With {.Flip = flip}
            a.Settings.Peers(0).Port = px.Port
            Dim t = a.Send(a.Settings.Peers(0), {one, two})
            Wait("done", Function() t.IsOver)
            Assert.Equal("", t.Error)
            Assert.Equal(1, px.Cuts)
        End Using
        Assert.True(Same(two, Path.Combine(b.Settings.SaveFolder, "large.bin")))
        Assert.Equal(2, Directory.GetFiles(b.Settings.SaveFolder).Length)
    End Sub

    <Fact>
    Public Sub Strangers_get_nothing()
        Dim a = Make("A"), b = Make("B")
        a.Settings.Peers.Add(New Peer With {.Id = b.Me_.Id, .Name = "B", .Ip = "127.0.0.1", .Port = b.Port})       ' B doesn't know A
        Dim t = a.Send(a.Settings.Peers(0), {Sample("x.bin", 10)})
        Wait("refused", Function() t.IsOver)
        Assert.Equal("unpaired", t.Error)
        Assert.False(Directory.Exists(b.Settings.SaveFolder))
        Assert.Equal("closed", Assert.Throws(Of ProtocolException)(Sub() a.PairWith(New Nearby With {.Id = b.Me_.Id.Substring(0, 32), .Name = "B", .Ip = "127.0.0.1", .Port = b.Port})).Code)
    End Sub

    <Fact>
    Public Sub Qr_works_once()
        Dim a = Make("A"), b = Make("B"), c = Make("C")
        b.Visible = True
        Dim qr = b.NewQr()
        a.PairWithQr(WithLoopback(qr))
        Wait("paired", Function() b.Settings.Peers.Count = 1)
        Assert.Equal(a.Me_.Id, b.Settings.Peers(0).Id)
        Assert.Equal(b.Me_.Id, a.Settings.Peers(0).Id)
        Assert.Equal("token", Assert.Throws(Of ProtocolException)(Sub() c.PairWithQr(WithLoopback(qr))).Code)
        Dim old = b.NewQr()
        b.Visible = False
        Assert.Equal("token", Assert.Throws(Of ProtocolException)(Sub() c.PairWithQr(WithLoopback(old))).Code)
        Assert.Single(b.Settings.Peers)
        ' saved on disk
        Assert.Single(AppSettings.Load(Path.Combine(_dir, "B.json")).Peers)
    End Sub

    Private Shared Function WithLoopback(qr As String) As String
        Dim b = qr.Substring(10).Replace("-"c, "+"c).Replace("_"c, "/"c)
        Dim o = JsonNode.Parse(Convert.FromBase64String(b.PadRight(((b.Length + 3) \ 4) * 4, "="c))).AsObject()
        o("a") = New JsonArray(JsonValue.Create("8.8.8.8"), JsonValue.Create("127.0.0.1"))
        Return "FILELEAP1:" & Convert.ToBase64String(Encoding.UTF8.GetBytes(o.ToJsonString()))
    End Function

    <Theory>
    <InlineData(True, True)>
    <InlineData(True, False)>
    <InlineData(False, True)>
    Public Sub Both_users_must_agree_on_the_code(yesA As Boolean, yesB As Boolean)
        Dim qa As Answers = Nothing, qb As Answers = Nothing
        Dim a = Make("A", qa), b = Make("B", qb)
        qa.Yes = yesA
        qb.Yes = yesB
        b.Visible = True
        Dim n As New Nearby With {.Id = b.Me_.Id.Substring(0, 32), .Name = "B", .Kind = "windows", .Ip = "127.0.0.1", .Port = b.Port}
        If yesA AndAlso yesB Then
            a.PairWith(n)
            Wait("paired", Function() b.Settings.Peers.Count = 1 AndAlso a.Settings.Peers.Count = 1)
        Else
            Assert.Equal("refused", Assert.Throws(Of ProtocolException)(Sub() a.PairWith(n)).Code)
            Thread.Sleep(300)
            Assert.Empty(a.Settings.Peers)
            Assert.Empty(b.Settings.Peers)
        End If
        Assert.Equal(qa.Code, qb.Code)
    End Sub

    <Fact>
    Public Sub Asking_first_and_declining()
        Dim qb As Answers = Nothing
        Dim a = Make("A"), b = Make("B", qb)
        Know(a, b)
        b.Settings.AskBefore = True
        qb.Yes = False
        Dim t = a.Send(a.Settings.Peers(0), {Sample("x.bin", 10)})
        Wait("declined", Function() t.IsOver)
        Assert.Equal("refused", t.Error)
        Assert.Equal(1, qb.Asked)
        qb.Yes = True
        t = a.Send(a.Settings.Peers(0), {Sample("x.bin", 10)})
        Wait("accepted", Function() t.IsOver)
        Assert.Equal(TransferState.Done, t.State)
    End Sub

    <Theory>
    <InlineData(True)>
    <InlineData(False)>
    Public Sub Cancel_reaches_the_other_side(bySender As Boolean)
        Dim a = Make("A"), b = Make("B")
        Know(a, b)
        Dim got As Transfer = Nothing
        AddHandler b.TransferAdded, Sub(x) got = x
        Dim t = a.Send(a.Settings.Peers(0), {Sample("x.bin", 200000000)})
        Wait("running", Function() got IsNot Nothing AndAlso got.Done > 1000000)
        If bySender Then t.Cancel() Else got.Cancel()
        Wait("both over", Function() t.IsOver AndAlso got.IsOver, 8)
        Assert.Equal(TransferState.Cancelled, If(bySender, t, got).State)
        Assert.NotEqual(TransferState.Done, If(bySender, got, t).State)
        Wait("nothing left", Function() Not Directory.Exists(Path.Combine(b.Settings.SaveFolder, Incoming.TempName)), 5)
        Assert.Empty(Directory.GetFiles(b.Settings.SaveFolder))
    End Sub

    <Fact>
    Public Sub A_device_that_is_not_there()
        Dim a = Make("A")
        a.Settings.Peers.Add(New Peer With {.Id = Identity.Create().Id, .Name = "B", .Ip = "127.0.0.1", .Port = 9})
        Dim t = a.Send(a.Settings.Peers(0), {Sample("x.bin", 10)})
        Wait("offline", Function() t.IsOver)
        Assert.Equal("offline", t.Error)
    End Sub

    ''' <summary>A connected device that misbehaves on purpose.</summary>
    <Theory>
    <InlineData("path")>
    <InlineData("more")>
    <InlineData("hash")>
    <InlineData("negative")>
    <InlineData("order")>
    <InlineData("garbage")>
    Public Sub Bad_senders_write_nothing(what As String)
        Dim b = Make("B")
        Dim me_ = Identity.Create()
        b.Settings.Peers.Add(New Peer With {.Id = me_.Id, .Name = "bad"})
        Dim ch = SecureChannel.Open(New TcpClient("127.0.0.1", b.Port), True, me_, b.Me_.Id)
        Dim say = Sub(s As String) ch.Send(JsonNode.Parse(s.Replace("'"c, """"c)).AsObject())
        say("{'t':'hello','w':'send','n':'bad','p':1}")
        Assert.Equal("hello", J.Str(ch.Read(), "t"))
        If what = "garbage" Then
            ch.WriteFrame(1, New Byte(500000) {}, 0, 500000)
        Else
            say("{'t':'offer','id':'" & New String("a"c, 32) & "','count':1,'total':5}")
            say("{'t':'items','a':[{'p':'" & If(what = "path", "../evil.txt", "x.txt") & "','s':" & If(what = "negative", "-5", "5") & "}]}")
        End If
        Try
            If what <> "path" AndAlso what <> "negative" AndAlso what <> "garbage" Then
                Assert.Equal("go", J.Str(ch.Read(), "t"))
                say("{'t':'file','i':" & If(what = "order", "7", "0") & ",'off':0}")
                ch.WriteFrame(2, New Byte(99) {}, 0, If(what = "more", 6, 5))
                say("{'t':'end','i':0,'sha':'" & New String("0"c, 64) & "'}")
                say("{'t':'done'}")
                Dim m = ch.Read()
                If what = "hash" Then
                    While J.Str(m, "t") <> "result"
                        m = ch.Read()
                    End While
                    Assert.Single(J.Arr(m, "bad"))
                    ch.Dispose()
                    Return
                End If
            End If
            Assert.Throws(Of EndOfStreamException)(Sub()
                                                       While True
                                                           ch.Read()
                                                       End While
                                                   End Sub)
        Catch ex As IOException         ' closed
        Finally
            If Directory.Exists(b.Settings.SaveFolder) Then Assert.Empty(Directory.GetFiles(b.Settings.SaveFolder))
            Assert.False(File.Exists(Path.Combine(_dir, "evil.txt")))
        End Try
    End Sub

    <Fact>
    Public Sub Noise_on_the_port_does_no_harm()
        Dim a = Make("A"), b = Make("B")
        Know(a, b)
        For i As Integer = 1 To 40
            Try
                Dim c As New TcpClient("127.0.0.1", b.Port)
                c.GetStream().Write(RandomNumberGenerator.GetBytes(300), 0, 300)
                If i Mod 2 = 0 Then c.Close()
            Catch ex As IOException
            End Try
        Next
        Using u As New UdpClient()
            For Each s In {"", "{", "[]", "{""fl"":1}", "{""fl"":1,""t"":""q"",""i"":5,""p"":""x""}", "{""fl"":1,""fl"":2}", New String("["c, 1900)}
                u.Send(Encoding.UTF8.GetBytes(s), "127.0.0.1", _udp)
            Next
        End Using
        Thread.Sleep(300)
        Dim t = a.Send(a.Settings.Peers(0), {Sample("x.bin", 10)})
        Wait("still works", Function() t.IsOver)
        Assert.Equal(TransferState.Done, t.State)
    End Sub

    <Fact>
    Public Sub Settings_survive_a_broken_file()
        Dim f = Path.Combine(_dir, "s.json")
        File.WriteAllText(f, "{ broken")
        Dim s = AppSettings.Load(f)
        s.SaveFolder = "D:\x"
        s.Save()
        Assert.Equal("D:\x", AppSettings.Load(f).SaveFolder)
    End Sub

    <Fact>
    Public Sub Device_key_is_kept()
        Dim f = Path.Combine(_dir, "key.dat")
        Dim same As Func(Of Byte(), Byte()) = Function(x) x.Reverse().ToArray()
        Assert.Equal(Identity.LoadOrCreate(f, same, same).Id, Identity.LoadOrCreate(f, same, same).Id)
    End Sub

    <Fact>
    Public Sub Only_signed_updates_of_the_right_version()
        Using k = ECDsa.Create(ECCurve.NamedCurves.nistP256), other = ECDsa.Create(ECCurve.NamedCurves.nistP256)
            Dim pub = Convert.ToBase64String(k.ExportSubjectPublicKeyInfo())
            Dim sums = Encoding.UTF8.GetBytes("# FileLeap 1.2.0" & vbLf & New String("a"c, 64) & "  FileLeap-win-x64.zip" & vbLf)
            Dim sign = Function(key As ECDsa) key.SignData(sums, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)
            Dim good = sign(k)
            Assert.Equal(New String("a"c, 64), Updater.HashFor(sums, good, pub, New Version(1, 2, 0), "FileLeap-win-x64.zip"))
            Assert.Throws(Of InvalidDataException)(Sub() Updater.HashFor(sums, good, pub, New Version(1, 3, 0), "FileLeap-win-x64.zip"))
            Assert.Throws(Of InvalidDataException)(Sub() Updater.HashFor(sums, sign(other), pub, New Version(1, 2, 0), "FileLeap-win-x64.zip"))
            Assert.Throws(Of InvalidDataException)(Sub() Updater.HashFor(sums, good, pub, New Version(1, 2, 0), "other.zip"))
            sums(70) = CByte(sums(70) Xor 1)
            Assert.Throws(Of InvalidDataException)(Sub() Updater.HashFor(sums, good, pub, New Version(1, 2, 0), "FileLeap-win-x64.zip"))
        End Using
        Assert.Equal(New Version(1, 2, 0), Updater.VersionFrom("https://github.com/polemarxos/FileLeap/releases/tag/1.2.0"))
        Assert.Null(Updater.VersionFrom("https://evil.example/polemarxos/FileLeap/releases/tag/1.2.0"))
        Assert.Null(Updater.VersionFrom("https://github.com/polemarxos/FileLeap/releases"))
        Assert.True(Updater.VersionFrom("https://github.com/polemarxos/FileLeap/releases/tag/1.10.0") > New Version(1, 9, 9))
    End Sub

    ''' <summary>A connected device that sends nonsense again and again: nothing may land outside the folder, and FileLeap must go on working.</summary>
    <Fact>
    Public Sub Random_messages_from_a_connected_device()
        Dim b = Make("B"), a = Make("A")
        Dim me_ = Identity.Create(), r As New Random(5)
        b.Settings.Peers.Add(New Peer With {.Id = me_.Id, .Name = "bad"})
        Know(a, b)
        Dim paths = {"x.txt", "../x.txt", "a/b.txt", "a/../../x.txt", "C:/x.txt", "CON", "a/", "", New String("y"c, 1100), "f/g/h.txt", "x:y.txt", "\\\\srv\\s.txt"}
        Dim numbers = {"0", "1", "5", "-1", "9223372036854775807", "1e9", "null", """5""", "[]", "2147483648"}
        Dim before = Directory.GetFiles(_dir, "*", SearchOption.TopDirectoryOnly).Length
        For round As Integer = 1 To 250
            Dim n = Function() numbers(r.Next(numbers.Length)), p = Function() paths(r.Next(paths.Length))
            Try
                Using ch = SecureChannel.Open(New TcpClient("127.0.0.1", b.Port), True, me_, b.Me_.Id)
                    Dim say = Sub(s As String) ch.Send(JsonNode.Parse(s.Replace("'"c, """"c)).AsObject())
                    say("{'t':'hello','w':'send','n':'bad','p':1}")
                    say("{'t':'offer','id':'" & r.Next().ToString("x8") & New String("b"c, 24) & "','count':" & If(r.Next(3) = 0, n(), "2") & ",'total':" & If(r.Next(3) = 0, n(), "5") & "}")
                    say("{'t':'items','a':[{'p':'" & p() & "','s':" & If(r.Next(3) = 0, n(), "5") & ",'m':" & n() & "},{'p':'" & p() & "','d':true}]}")
                    For k As Integer = 1 To 6
                        Select Case r.Next(6)
                            Case 0 : say("{'t':'file','i':" & If(r.Next(2) = 0, n(), "0") & ",'off':" & If(r.Next(2) = 0, n(), "0") & "}")
                            Case 1 : ch.WriteFrame(2, New Byte(99) {}, 0, r.Next(8))
                            Case 2 : say("{'t':'end','i':" & n() & ",'sha':'zz'}")
                            Case 3 : say("{'t':'skip','i':" & n() & "}")
                            Case 4 : say("{'t':'done'}")
                            Case 5 : ch.WriteFrame(CByte(r.Next(4)), RandomNumberGenerator.GetBytes(20), 0, 20)
                        End Select
                    Next
                    Thread.Sleep(4)
                End Using
            Catch ex As IOException
            End Try
        Next
        Assert.Empty(Directory.GetFiles(_dir, "x*", SearchOption.TopDirectoryOnly))
        Dim t = a.Send(a.Settings.Peers(0), {Sample("still.bin", 1000)})
        Wait("still works", Function() t.IsOver)
        Assert.Equal(TransferState.Done, t.State)
        Assert.False(File.ReadAllText(Path.Combine(_dir, "log.txt")).Contains("incoming ended"), "every wrong message is handled")
    End Sub
End Class
