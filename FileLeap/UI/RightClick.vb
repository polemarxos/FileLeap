Option Strict On
Imports System.Runtime.InteropServices
Imports System.Runtime.InteropServices.ComTypes
Imports System.Windows.Forms
Imports Microsoft.Win32

Namespace FileLeap

    ''' <summary>
    ''' "Send with FileLeap" in Explorer's right-click menu, for files and folders. Explorer hands over everything that is selected
    ''' in one go (an ordinary command would start the program once for every file). All entries are only for this user.
    ''' </summary>
    Public Module RightClick
        Private Const ClassGuid As String = "7C1D3E52-9B0A-4F2C-8E6B-5A4F0D2C91E7"
        Private Const Classes As String = "Software\Classes\"
        Private ReadOnly Places As String() = {Classes & "*\shell\FileLeap", Classes & "Directory\shell\FileLeap"}
        Private Const Server As String = Classes & "CLSID\{" & ClassGuid & "}"

        Public ReadOnly Property IsOn As Boolean
            Get
                Using k As RegistryKey = Registry.CurrentUser.OpenSubKey(Places(0) & "\DropTarget"), s As RegistryKey = Registry.CurrentUser.OpenSubKey(Server & "\LocalServer32")
                    Return k IsNot Nothing AndAlso s IsNot Nothing
                End Using
            End Get
        End Property

        Public Sub SetOn(on_ As Boolean)
            If Not on_ Then
                For Each p In Places
                    Registry.CurrentUser.DeleteSubKeyTree(p, False)
                Next
                Registry.CurrentUser.DeleteSubKeyTree(Server, False)
                Return
            End If
            Using s As RegistryKey = Registry.CurrentUser.CreateSubKey(Server & "\LocalServer32")
                s.SetValue("", """" & Environment.ProcessPath & """ --from-explorer")
            End Using
            For Each p In Places
                Using k As RegistryKey = Registry.CurrentUser.CreateSubKey(p), d As RegistryKey = k.CreateSubKey("DropTarget")
                    k.SetValue("", L("Send with FileLeap", "Αποστολή με FileLeap"))
                    k.SetValue("Icon", """" & Environment.ProcessPath & """,0")
                    k.SetValue("MultiSelectModel", "Player")
                    d.SetValue("CLSID", "{" & ClassGuid & "}")
                End Using
            Next
        End Sub

        <ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("00000001-0000-0000-C000-000000000046")>
        Private Interface IClassFactory
            <PreserveSig> Function CreateInstance(outer As IntPtr, ByRef iid As Guid, ByRef result As IntPtr) As Integer
            <PreserveSig> Function LockServer(lock As Boolean) As Integer
        End Interface

        <ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("00000122-0000-0000-C000-000000000046")>
        Private Interface IOleDropTarget
            <PreserveSig> Function DragEnter(data As ComTypes.IDataObject, keys As Integer, point As Long, ByRef effect As Integer) As Integer
            <PreserveSig> Function DragOver(keys As Integer, point As Long, ByRef effect As Integer) As Integer
            <PreserveSig> Function DragLeave() As Integer
            <PreserveSig> Function Drop(data As ComTypes.IDataObject, keys As Integer, point As Long, ByRef effect As Integer) As Integer
        End Interface

        <DllImport("ole32.dll")>
        Private Function CoRegisterClassObject(ByRef clsid As Guid, <MarshalAs(UnmanagedType.IUnknown)> factory As Object, context As Integer, flags As Integer, ByRef cookie As Integer) As Integer
        End Function

        <ComVisible(True), ClassInterface(ClassInterfaceType.None)>
        Private Class Receiver
            Implements IClassFactory, IOleDropTarget

            Public Got As Action(Of String())

            Public Function CreateInstance(outer As IntPtr, ByRef iid As Guid, ByRef result As IntPtr) As Integer Implements IClassFactory.CreateInstance
                result = IntPtr.Zero
                If outer <> IntPtr.Zero Then Return &H80040110       ' CLASS_E_NOAGGREGATION
                Dim me_ As IntPtr = Marshal.GetIUnknownForObject(Me)
                Try
                    Return Marshal.QueryInterface(me_, iid, result)
                Finally
                    Marshal.Release(me_)
                End Try
            End Function
            Public Function LockServer(lock As Boolean) As Integer Implements IClassFactory.LockServer
                Return 0
            End Function

            Public Function DragEnter(data As ComTypes.IDataObject, keys As Integer, point As Long, ByRef effect As Integer) As Integer Implements IOleDropTarget.DragEnter
                effect = 1
                Return 0
            End Function
            Public Function DragOver(keys As Integer, point As Long, ByRef effect As Integer) As Integer Implements IOleDropTarget.DragOver
                effect = 1
                Return 0
            End Function
            Public Function DragLeave() As Integer Implements IOleDropTarget.DragLeave
                Return 0
            End Function
            Public Function Drop(data As ComTypes.IDataObject, keys As Integer, point As Long, ByRef effect As Integer) As Integer Implements IOleDropTarget.Drop
                effect = 0
                Try
                    Dim files = TryCast(New DataObject(data).GetData(DataFormats.FileDrop), String())
                    If files IsNot Nothing AndAlso files.Length > 0 Then
                        effect = 1
                        Got(files)
                    End If
                Catch ex As Exception
                    Log.Write("Explorer's files could not be read", ex)
                End Try
                Return 0
            End Function
        End Class

        Private _receiver As Receiver

        ''' <summary>From now on this copy takes what Explorer sends. got must return at once: Explorer waits for it.</summary>
        Public Sub Listen(got As Action(Of String()))
            _receiver = New Receiver With {.Got = got}
            Dim cookie As Integer
            Dim hr As Integer = CoRegisterClassObject(New Guid(ClassGuid), _receiver, 4, 1, cookie)       ' local server, for many uses
            If hr <> 0 Then Log.Write("Explorer can't reach this copy: 0x" & hr.ToString("x8"))
        End Sub
    End Module

End Namespace
