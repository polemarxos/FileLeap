Option Strict On
Imports System.Collections.Generic
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

Namespace FileLeap

    ''' <summary>The engine, seen from the windows: everything here runs on their thread.</summary>
    Public Class Center
        Implements IQuestions

        Public ReadOnly Property Node As Node
        Public ReadOnly Property Settings As AppSettings
        Public ReadOnly Property Transfers As New List(Of Transfer)
        Private ReadOnly _anchor As Control

        Public Event PeersChanged()
        Public Event NearbyChanged()
        Public Event QrSpent()
        Public Event Paired(p As Peer)
        Public Event TransfersChanged()
        ''' <summary>A transfer has just ended.</summary>
        Public Event Ended(t As Transfer)

        Public Sub New(anchor As Control, settings As AppSettings, identity As Identity, Optional udpPort As Integer = Node.DefaultPort)
            _anchor = anchor
            Me.Settings = settings
            Node = New Node(identity, settings, Me, udpPort:=udpPort)
            AddHandler Node.PeersChanged, Sub() SafeBeginInvoke(_anchor, Sub() RaiseEvent PeersChanged())
            AddHandler Node.NearbyChanged, Sub() SafeBeginInvoke(_anchor, Sub() RaiseEvent NearbyChanged())
            AddHandler Node.QrSpent, Sub() SafeBeginInvoke(_anchor, Sub() RaiseEvent QrSpent())
            AddHandler Node.Paired, Sub(p) SafeBeginInvoke(_anchor, Sub() RaiseEvent Paired(p))
            AddHandler Node.TransferAdded, Sub(t) SafeBeginInvoke(_anchor, Sub() Add(t))
        End Sub

        Public Shared Function DeviceKey() As Identity
            Dim extra As Byte() = System.Text.Encoding.ASCII.GetBytes("FileLeap device key")
            Return Identity.LoadOrCreate(IO.Path.Combine(AppPaths.DataFolder(), "key.dat"),
                Function(b) ProtectedData.Protect(b, extra, DataProtectionScope.CurrentUser), Function(b) ProtectedData.Unprotect(b, extra, DataProtectionScope.CurrentUser))
        End Function

        Public Sub Add(t As Transfer)
            Transfers.Insert(0, t)
            While Transfers.Count > 100 AndAlso Transfers(Transfers.Count - 1).IsOver
                Transfers.RemoveAt(Transfers.Count - 1)
            End While
            Dim told As Boolean = False
            Dim look = Sub()
                           RaiseEvent TransfersChanged()
                           If t.IsOver AndAlso Not told Then
                               told = True
                               RaiseEvent Ended(t)
                           End If
                       End Sub
            AddHandler t.Changed, Sub(x) SafeBeginInvoke(_anchor, look)
            look()
        End Sub

        Public ReadOnly Property IsBusy As Boolean
            Get
                Return Transfers.Any(Function(t) Not t.IsOver)
            End Get
        End Property

        Private Function OnScreen(make As Func(Of QuestionForm), [stop] As CancellationToken) As Boolean
            Dim answer As New TaskCompletionSource(Of Boolean)
            _anchor.BeginInvoke(Sub()
                                    Dim f As QuestionForm = make()
                                    AddHandler f.FormClosed, Sub() answer.TrySetResult(f.Answer)
                                    f.Show()
                                    f.Activate()
                                    [stop].Register(Sub() SafeBeginInvoke(_anchor, Sub() f.Close()))
                                End Sub)
            Return answer.Task.GetAwaiter().GetResult()
        End Function

        Public Function SameCode(name As String, code As String, [stop] As CancellationToken) As Boolean Implements IQuestions.SameCode
            Return OnScreen(Function() QuestionForm.Code(name, code), [stop])
        End Function

        Public Function Receive(name As String, title As String, files As Integer, bytes As Long, [stop] As CancellationToken) As Boolean Implements IQuestions.Receive
            Return OnScreen(Function() QuestionForm.Receive(name, title, files, bytes), [stop])
        End Function
    End Class

End Namespace
