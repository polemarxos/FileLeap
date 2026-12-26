Option Strict On
Imports System.Diagnostics
Imports System.IO
Imports System.IO.Compression
Imports System.Net.Http
Imports System.Reflection
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Threading.Tasks

Namespace FileLeap

    ''' <summary>
    ''' Finds a newer release on GitHub and replaces the exe. A release is accepted only if its list of checksums carries a valid
    ''' signature and names the same version: a changed file, an older version, or a taken-over GitHub account can't get in.
    ''' </summary>
    Public Module Updater
        Public Const Repo As String = "polemarxos/FileLeap"
        Public Const ZipName As String = "FileLeap-win-x64.zip"
        Public Const ExeName As String = "FileLeap.exe"
        ''' <summary>Public key (ECDSA P-256) of the signature on SHA256SUMS.txt.</summary>
        Public Const UpdateSigningKey As String = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEd9tzjnfjHlxLz0P9lU+MW6Fbn9Qv2JNZB0X53cyINH6x7+aW7nuk6xxwmTcjVtOK4Y3+SIeApsvZ9wFhnc4rAw=="
        Public Const ReleasesPage As String = "https://github.com/" & Repo & "/releases"

        Private ReadOnly Http As HttpClient = Client(True)
        Private ReadOnly HttpStay As HttpClient = Client(False)

        Private Function Client(follow As Boolean) As HttpClient
            Dim c As New HttpClient(New HttpClientHandler With {.AllowAutoRedirect = follow}) With {.Timeout = TimeSpan.FromMinutes(20)}
            c.DefaultRequestHeaders.UserAgent.ParseAdd("FileLeap-Updater")
            Return c
        End Function

        Public Function CurrentVersion() As Version
            Dim v As Version = Assembly.GetExecutingAssembly().GetName().Version
            Return New Version(Math.Max(0, v.Major), Math.Max(0, v.Minor), Math.Max(0, v.Build))
        End Function

        ''' <summary>Version in the address of a release page, or Nothing.</summary>
        Public Function VersionFrom(url As String) As Version
            Dim m As Match = Regex.Match(If(url, ""), "^https://github\.com/polemarxos/FileLeap/releases/tag/(\d{1,5}\.\d{1,5}\.\d{1,5})$", RegexOptions.IgnoreCase)
            Return If(m.Success, Version.Parse(m.Groups(1).Value), Nothing)
        End Function

        ''' <summary>A newer version, or Nothing. Uses the ordinary web address, which has no limit of requests per hour.</summary>
        Public Async Function NewerAsync() As Task(Of Version)
            Using r As HttpResponseMessage = Await HttpStay.GetAsync(ReleasesPage & "/latest", HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(False)
                If CInt(r.StatusCode) < 300 OrElse CInt(r.StatusCode) > 399 Then Throw New HttpRequestException("HTTP " & CInt(r.StatusCode))
                Dim v As Version = VersionFrom(r.Headers.Location?.ToString())
                Return If(v IsNot Nothing AndAlso v > CurrentVersion(), v, Nothing)
            End Using
        End Function

        Public Function Verify(sums As Byte(), signature As Byte(), publicKey As String) As Boolean
            Try
                Using ec As ECDsa = ECDsa.Create()
                    ec.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), Nothing)
                    Return ec.VerifyData(sums, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)
                End Using
            Catch ex As CryptographicException
                Return False
            End Try
        End Function

        ''' <summary>The checksum of a file in a signed list. The first line names the version, so an old list can't pass for a new one.</summary>
        Public Function HashFor(sums As Byte(), signature As Byte(), publicKey As String, version_ As Version, file As String) As String
            If Not Verify(sums, signature, publicKey) Then Throw New InvalidDataException("The signature of this release is not valid, so it is not installed.")
            Dim lines As String() = Encoding.UTF8.GetString(sums).Replace(vbCr, "").Split(ChrW(10))
            If lines(0) <> "# FileLeap " & version_.ToString(3) Then Throw New InvalidDataException("The signed list is for another version, so it is not installed.")
            For Each line In lines
                Dim m As Match = Regex.Match(line, "^([0-9a-f]{64}) [ *](.+)$")
                If m.Success AndAlso m.Groups(2).Value = file Then Return m.Groups(1).Value
            Next
            Throw New InvalidDataException("The signed list doesn't have " & file)
        End Function

        ''' <summary>Downloads and checks the new version. Returns the path of the new exe.</summary>
        Public Async Function PrepareAsync(version_ As Version, onProgress As Action(Of Integer)) As Task(Of String)
            Dim base As String = ReleasesPage & "/download/" & version_.ToString(3) & "/"
            Dim sums As Byte() = Await Http.GetByteArrayAsync(base & "SHA256SUMS.txt").ConfigureAwait(False)
            Dim sig As Byte() = Await Http.GetByteArrayAsync(base & "SHA256SUMS.txt.sig").ConfigureAwait(False)
            Dim expected As String = HashFor(sums, sig, UpdateSigningKey, version_, ZipName)
            Dim folder As String = Path.Combine(AppPaths.DataFolder(), "update")
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
            Directory.CreateDirectory(folder)
            Dim zip As String = Path.Combine(folder, ZipName), fresh As String = Path.Combine(folder, "FileLeap.new.exe")
            Using r As HttpResponseMessage = Await Http.GetAsync(base & ZipName, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(False)
                r.EnsureSuccessStatusCode()
                Dim total As Long = If(r.Content.Headers.ContentLength, 0L), done As Long = 0
                Using src As Stream = Await r.Content.ReadAsStreamAsync().ConfigureAwait(False), fs As New FileStream(zip, FileMode.CreateNew)
                    Dim buf(81919) As Byte
                    While True
                        Dim n As Integer = Await src.ReadAsync(buf).ConfigureAwait(False)
                        If n <= 0 Then Exit While
                        Await fs.WriteAsync(buf.AsMemory(0, n)).ConfigureAwait(False)
                        done += n
                        If total > 0 Then onProgress?.Invoke(CInt(done * 100 \ total))
                    End While
                End Using
            End Using
            ' the same open file is checked and unpacked, so it can't be swapped in between
            Using fs As New FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read)
                If Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant() <> expected Then Throw New InvalidDataException("The download is not what was published, so it is not installed.")
                fs.Position = 0
                Using za As New ZipArchive(fs, ZipArchiveMode.Read)
                    Dim e As ZipArchiveEntry = za.GetEntry(ExeName)
                    If e Is Nothing Then Throw New InvalidDataException(ExeName & " is not in the download.")
                    e.ExtractToFile(fresh, True)
                End Using
            End Using
            File.Delete(zip)
            Return fresh
        End Function

        ''' <summary>After this program exits: replaces the exe (retrying while it is still in use) and starts it again.</summary>
        Public Sub LaunchSwap(newExe As String, hidden As Boolean)
            Dim sys As String = Environment.SystemDirectory
            Dim lines As String() = {
                "@echo off",
                "set /a n=0",
                ":retry",
                """%FL_PING%"" -n 2 127.0.0.1 >nul",
                "move /y ""%FL_NEW%"" ""%FL_CUR%"" >nul 2>&1 && goto ok",
                "set /a n+=1",
                "if %n% lss 30 goto retry",
                ":ok",
                "start """" ""%FL_CUR%"" " & If(hidden, "--tray", "")}
            Dim script As String = Path.Combine(Path.GetDirectoryName(newExe), "swap.cmd")
            File.WriteAllLines(script, lines, Encoding.ASCII)
            Dim psi As New ProcessStartInfo(Path.Combine(sys, "cmd.exe"), "/d /c """ & script & """") With {.CreateNoWindow = True, .UseShellExecute = False, .WorkingDirectory = sys}
            psi.Environment("FL_PING") = Path.Combine(sys, "ping.exe")
            psi.Environment("FL_NEW") = newExe
            psi.Environment("FL_CUR") = Environment.ProcessPath
            Process.Start(psi)
        End Sub
    End Module

End Namespace
