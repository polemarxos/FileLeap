Option Strict On
Imports System.ComponentModel
Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Runtime.InteropServices.ComTypes
Imports System.Text
Imports Microsoft.Win32

Namespace FileLeap

    ''' <summary>FileLeap's small places in Windows: start with Windows, right-click > Send to, firewall. All only for this user, except the firewall.</summary>
    Public Module Shell
        Private Const RunKey As String = "Software\Microsoft\Windows\CurrentVersion\Run"
        Private Const ApprovedKey As String = "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"

        Public Property StartWithWindows As Boolean
            Get
                Using k As RegistryKey = Registry.CurrentUser.OpenSubKey(RunKey), a As RegistryKey = Registry.CurrentUser.OpenSubKey(ApprovedKey)
                    ' Task Manager turns an entry off with an odd first byte
                    Dim off = TryCast(a?.GetValue("FileLeap"), Byte())
                    Return k?.GetValue("FileLeap") IsNot Nothing AndAlso Not (off IsNot Nothing AndAlso off.Length > 0 AndAlso (off(0) And 1) = 1)
                End Using
            End Get
            Set(value As Boolean)
                Using k As RegistryKey = Registry.CurrentUser.CreateSubKey(RunKey), a As RegistryKey = Registry.CurrentUser.OpenSubKey(ApprovedKey, True)
                    a?.DeleteValue("FileLeap", False)
                    If value Then k.SetValue("FileLeap", """" & Environment.ProcessPath & """ --tray") Else k.DeleteValue("FileLeap", False)
                End Using
            End Set
        End Property

        ''' <summary>The portable copy may have been moved since.</summary>
        Public Sub Refresh(sendTo As Boolean)
            Try
                Using k As RegistryKey = Registry.CurrentUser.OpenSubKey(RunKey, True)
                    If k?.GetValue("FileLeap") IsNot Nothing Then k.SetValue("FileLeap", """" & Environment.ProcessPath & """ --tray")
                End Using
                SetMenus(sendTo)
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is COMException OrElse TypeOf ex Is Security.SecurityException
                Log.Write("Windows entries could not be refreshed", ex)
            End Try
        End Sub

        <ComImport, Guid("00021401-0000-0000-C000-000000000046")>
        Private Class ShellLink
        End Class

        <ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")>
        Private Interface IShellLinkW
            Sub GetPath(<Out, MarshalAs(UnmanagedType.LPWStr)> file As StringBuilder, max As Integer, data As IntPtr, flags As Integer)
            Sub GetIDList(ByRef pidl As IntPtr)
            Sub SetIDList(pidl As IntPtr)
            Sub GetDescription(<Out, MarshalAs(UnmanagedType.LPWStr)> name As StringBuilder, max As Integer)
            Sub SetDescription(<MarshalAs(UnmanagedType.LPWStr)> name As String)
            Sub GetWorkingDirectory(<Out, MarshalAs(UnmanagedType.LPWStr)> dir As StringBuilder, max As Integer)
            Sub SetWorkingDirectory(<MarshalAs(UnmanagedType.LPWStr)> dir As String)
            Sub GetArguments(<Out, MarshalAs(UnmanagedType.LPWStr)> args As StringBuilder, max As Integer)
            Sub SetArguments(<MarshalAs(UnmanagedType.LPWStr)> args As String)
            Sub GetHotkey(ByRef key As Short)
            Sub SetHotkey(key As Short)
            Sub GetShowCmd(ByRef cmd As Integer)
            Sub SetShowCmd(cmd As Integer)
            Sub GetIconLocation(<Out, MarshalAs(UnmanagedType.LPWStr)> path As StringBuilder, max As Integer, ByRef index As Integer)
            Sub SetIconLocation(<MarshalAs(UnmanagedType.LPWStr)> path As String, index As Integer)
            Sub SetRelativePath(<MarshalAs(UnmanagedType.LPWStr)> path As String, reserved As Integer)
            Sub Resolve(hwnd As IntPtr, flags As Integer)
            Sub SetPath(<MarshalAs(UnmanagedType.LPWStr)> file As String)
        End Interface

        Public Function SendToFile() As String
            Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), "FileLeap.lnk")
        End Function

        ''' <summary>FileLeap in the right-click menu: a command of its own, and under Send to.</summary>
        Public Sub SetMenus(on_ As Boolean)
            SetSendTo(on_)
            RightClick.SetOn(on_)
        End Sub

        Public Sub SetSendTo(on_ As Boolean)
            If Not on_ Then
                File.Delete(SendToFile())
                Return
            End If
            Dim l As New ShellLink()
            Dim w As IShellLinkW = DirectCast(CObj(l), IShellLinkW)
            w.SetPath(Environment.ProcessPath)
            w.SetArguments("--send")
            w.SetIconLocation(Environment.ProcessPath, 0)
            DirectCast(CObj(l), IPersistFile).Save(SendToFile(), True)
            Marshal.FinalReleaseComObject(l)
        End Sub

        Public Enum FirewallState
            Unknown
            NoRule
            Allowed
            Blocked
        End Enum

        ''' <summary>What Windows Firewall says about this exe. A Block rule wins over every Allow rule.</summary>
        Public Function Firewall() As FirewallState
            Try
                Dim allowed As Boolean = False
                Using k As RegistryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\FirewallRules")
                    If k Is Nothing Then Return FirewallState.Unknown
                    For Each n In k.GetValueNames()
                        Dim r As String = TryCast(k.GetValue(n), String)
                        If r Is Nothing OrElse Not r.Contains("|Dir=In|") OrElse Not r.Contains("|Active=TRUE|") Then Continue For
                        Dim i As Integer = r.IndexOf("|App=", StringComparison.OrdinalIgnoreCase)
                        If i < 0 Then Continue For
                        Dim app As String = Environment.ExpandEnvironmentVariables(r.Substring(i + 5, r.IndexOf("|"c, i + 5) - i - 5))
                        If Not app.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) Then Continue For
                        If r.Contains("|Action=Block|") Then Return FirewallState.Blocked
                        If r.Contains("|Action=Allow|") Then allowed = True
                    Next
                End Using
                Return If(allowed, FirewallState.Allowed, FirewallState.NoRule)
            Catch ex As Exception When TypeOf ex Is Security.SecurityException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is ArgumentException
                Return FirewallState.Unknown
            End Try
        End Function

        ''' <summary>Windows asks for an administrator; then this exe runs once with --allow-firewall.</summary>
        Public Function AskForFirewall() As Boolean
            Try
                Using p As Process = Process.Start(New ProcessStartInfo(Environment.ProcessPath, "--allow-firewall") With {.UseShellExecute = True, .Verb = "runas"})
                    p.WaitForExit(30000)
                    Return p.HasExited AndAlso p.ExitCode = 0
                End Using
            Catch ex As Win32Exception        ' the user said no
                Return False
            End Try
        End Function

        ''' <summary>The administrator part: this exe may be reached from the local network only.</summary>
        Public Function AllowFirewall() As Integer
            Netsh("delete", "rule", "name=all", "dir=in", "program=" & Environment.ProcessPath)
            Return Netsh("add", "rule", "name=FileLeap", "dir=in", "action=allow", "program=" & Environment.ProcessPath, "remoteip=localsubnet", "profile=any", "enable=yes")
        End Function

        Private Function Netsh(ParamArray args As String()) As Integer
            Dim psi As New ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe")) With {.UseShellExecute = False, .CreateNoWindow = True}
            For Each a In {"advfirewall", "firewall"}
                psi.ArgumentList.Add(a)
            Next
            For Each a In args
                psi.ArgumentList.Add(a)
            Next
            Using p As Process = Process.Start(psi)
                p.WaitForExit()
                Return p.ExitCode
            End Using
        End Function

        ''' <summary>Shows a received file in Explorer. Never opens it: the user decides that.</summary>
        Public Sub Reveal(target As String)
            Try
                Dim explorer As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")
                If File.Exists(target) Then
                    Process.Start(New ProcessStartInfo(explorer, "/select,""" & target & """") With {.UseShellExecute = False})
                ElseIf Directory.Exists(target) Then
                    Dim psi As New ProcessStartInfo(explorer) With {.UseShellExecute = False}
                    psi.ArgumentList.Add(target)
                    Process.Start(psi)
                End If
            Catch ex As Win32Exception
                Log.Write("Explorer didn't open", ex)
            End Try
        End Sub

        Public Sub OpenWeb(url As String)
            Try
                Process.Start(New ProcessStartInfo(url) With {.UseShellExecute = True})
            Catch ex As Win32Exception
                Log.Write("The browser didn't open", ex)
            End Try
        End Sub
    End Module

End Namespace
