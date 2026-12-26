Option Strict On
Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks
Imports System.Windows.Forms

Namespace FileLeap

    Public Class MainForm
        Inherits Form

        Private ReadOnly _center As Center
        Private ReadOnly _logo As New PictureBox With {.SizeMode = PictureBoxSizeMode.Zoom, .Image = Theme.AppImage(48), .BackColor = Color.Transparent}
        Private ReadOnly _name As Label = Theme.MakeLabel("FileLeap", font:=Theme.TitleFont)
        Private ReadOnly _add As New FlatButton With {.Glyph = Theme.IcoAdd}
        Private ReadOnly _set As New FlatButton With {.Glyph = Theme.IcoSettings, .Kind = ButtonStyle.Ghost}
        Private ReadOnly _update As New FlatButton With {.Kind = ButtonStyle.Primary, .Visible = False}
        Private ReadOnly _devices As New DeviceStrip()
        Private ReadOnly _drop As New DropZone()
        Private ReadOnly _files As New FlatButton With {.Kind = ButtonStyle.Primary, .Glyph = Theme.IcoSend}
        Private ReadOnly _folder As New FlatButton With {.Glyph = Theme.IcoFolder}
        Private ReadOnly _list As New TransferList()
        Private ReadOnly _where As New Label With {.AutoEllipsis = True, .UseMnemonic = False, .TextAlign = ContentAlignment.MiddleLeft, .ForeColor = Theme.Muted, .BackColor = Color.Transparent}
        Private ReadOnly _change As New FlatButton()
        Private ReadOnly _open As New FlatButton()
        Private ReadOnly _tray As New NotifyIcon With {.Icon = Theme.AppIcon(), .Text = "FileLeap"}
        Private ReadOnly _clock As New Timer With {.Interval = 60000}
        Private _newVersion As Version
        Private _lastCheck As Long = Long.MinValue, _checking As Boolean, _quitting As Boolean, _lastReveal As String = ""
        Public Property StartHidden As Boolean

        Public Sub New(c As Center)
            _center = c
            Theme.ApplyForm(Me)
            Text = "FileLeap"
            AutoScaleMode = AutoScaleMode.None          ' everything is placed in Arrange, for the screen's scale
            StartPosition = FormStartPosition.CenterScreen
            ClientSize = New Size(Theme.Px(Me, 780), Theme.Px(Me, 660))
            MinimumSize = New Size(Theme.Px(Me, 600), Theme.Px(Me, 630))
            AllowDrop = True
            Controls.AddRange({_logo, _name, _add, _set, _update, _devices, _files, _folder, _drop, _list, _where, _change, _open})
            Texts()
            _devices.IsOnline = AddressOf c.Node.IsOnline
            AddHandler _devices.Chosen, AddressOf Texts
            AddHandler _devices.MenuFor, AddressOf DeviceMenu
            AddHandler _add.Click, Sub() AddDevice()
            AddHandler _set.Click, Sub() OpenSettings()
            AddHandler _files.Click, Sub() ChooseFiles()
            AddHandler _folder.Click, Sub() If _devices.Current Is Nothing Then AddDevice(True) Else ChooseFolder()
            AddHandler _open.Click, Sub()
                                        If FolderPick.CanWrite(SaveFolder) Then Shell.Reveal(SaveFolder) Else ChangeFolder()
                                    End Sub
            AddHandler _change.Click, Sub() ChangeFolder()
            AddHandler _update.Click, Async Sub() Await InstallUpdate()
            AddHandler c.PeersChanged, AddressOf Texts
            AddHandler c.TransfersChanged, Sub()
                                               _list.Items = c.Transfers
                                               _list.Reload()
                                           End Sub
            AddHandler c.Ended, AddressOf OnEnded
            AddHandler _tray.DoubleClick, Sub() ShowUp()
            AddHandler _tray.BalloonTipClicked, Sub() If _lastReveal <> "" Then Shell.Reveal(_lastReveal) Else ShowUp()
            AddHandler _clock.Tick, Async Sub() Await LookForUpdate()
            _clock.Start()
        End Sub

        Private ReadOnly Property SaveFolder As String
            Get
                Return If(_center.Settings.SaveFolder = "", AppSettings.SuggestedFolder(), _center.Settings.SaveFolder)
            End Get
        End Property

        Private Sub Texts()
            _devices.Peers = _center.Settings.PeerList()
            Dim p As Peer = _devices.Current
            _add.Text = L("Add device", "Προσθήκη συσκευής")
            _files.Text = If(p Is Nothing, L("Add device", "Προσθήκη συσκευής"), L("Choose files", "Επιλογή αρχείων"))
            _files.Glyph = If(p Is Nothing, Theme.IcoAdd, Theme.IcoSend)
            _folder.Text = If(p Is Nothing, L("Install on Android", "Εγκατάσταση σε Android"), L("Choose folder", "Επιλογή φακέλου"))
            _folder.Glyph = If(p Is Nothing, Theme.IcoPhone, Theme.IcoFolder)
            _drop.Line1 = If(p Is Nothing, L("Connect your phone first", "Σύνδεσε πρώτα το κινητό σου"), L("Drop files or folders here", "Άφησε εδώ αρχεία ή φακέλους"))
            _drop.Line2 = If(p Is Nothing, L("It's done once. After that the two find each other by themselves.", "Γίνεται μία φορά. Μετά βρίσκονται μόνα τους."), L("They will go to ", "Θα σταλούν στη συσκευή: ") & p.Name)
            _change.Text = L("Change", "Αλλαγή")
            _open.Text = L("Open", "Άνοιγμα")
            _where.Text = L("Received files: ", "Αρχεία που λαμβάνεις: ") & SaveFolder
            If _newVersion IsNot Nothing AndAlso Not _checking Then _update.Text = L("Update to ", "Ενημέρωση σε ") & _newVersion.ToString(3)
            _update.Visible = _newVersion IsNot Nothing
            Dim m As New ContextMenuStrip()
            m.Items.Add(L("Open FileLeap", "Άνοιγμα του FileLeap"), Nothing, Sub() ShowUp())
            m.Items.Add(L("Folder with received files", "Φάκελος με όσα έλαβες"), Nothing, Sub() Shell.Reveal(SaveFolder))
            m.Items.Add(New ToolStripSeparator())
            m.Items.Add(L("Quit", "Έξοδος"), Nothing, Sub() Quit())
            _tray.ContextMenuStrip?.Dispose()
            _tray.ContextMenuStrip = m
            _devices.Invalidate()
            _drop.Invalidate()
            _list.Invalidate()
            Arrange()
        End Sub

        Protected Overrides Sub OnResize(e As EventArgs)
            MyBase.OnResize(e)
            If _devices IsNot Nothing AndAlso IsHandleCreated Then Arrange()
        End Sub
        Protected Overrides Sub OnDpiChanged(e As DpiChangedEventArgs)
            MyBase.OnDpiChanged(e)
            Arrange()
        End Sub

        Private Sub Arrange()
            Dim m As Integer = Px(20), w As Integer = ClientSize.Width - 2 * m
            _logo.Bounds = New Rectangle(m, Px(16), Px(34), Px(34))
            _name.Location = New Point(m + Px(42), Px(18))
            _set.Bounds = New Rectangle(m + w - Px(38), Px(14), Px(38), Px(38))
            _add.Bounds = New Rectangle(_set.Left - Px(8) - Px(176), Px(14), Px(176), Px(38))
            _update.Bounds = New Rectangle(_add.Left - Px(8) - Px(170), Px(14), Px(170), Px(38))
            Dim y As Integer = Px(68)
            Dim any As Boolean = _devices.Peers.Count > 0          ' not .Visible: that is False until the window is open
            _devices.Visible = any
            If any Then
                _devices.Bounds = New Rectangle(m, y, w, Math.Min(2, _devices.Rows(w)) * Px(66))
                y = _devices.Bottom + Px(4)
            End If
            Dim bottom As Integer = ClientSize.Height - Px(58)
            _drop.Bounds = New Rectangle(m, y, w, Math.Max(Px(200), (bottom - y) * 48 \ 100))
            Dim by As Integer = _drop.Top + _drop.ButtonsTop(), bw As Integer = Px(If(any, 180, 215))
            _files.Bounds = New Rectangle(m + w \ 2 - bw - Px(5), by, bw, Px(40))
            _folder.Bounds = New Rectangle(m + w \ 2 + Px(5), by, bw, Px(40))
            For Each b In {_files, _folder}
                b.BackColor = Theme.Surface
                b.BringToFront()
            Next
            _list.Bounds = New Rectangle(m, _drop.Bottom + Px(14), w, Math.Max(Px(60), bottom - _drop.Bottom - Px(20)))
            _open.Bounds = New Rectangle(m + w - Px(92), bottom + Px(8), Px(92), Px(34))
            _change.Bounds = New Rectangle(_open.Left - Px(8) - Px(92), bottom + Px(8), Px(92), Px(34))
            _where.Bounds = New Rectangle(m, bottom + Px(8), _change.Left - m - Px(10), Px(34))
        End Sub
        Private Function Px(v As Integer) As Integer
            Return Theme.Px(Me, v)
        End Function

        ' ---- sending ----

        Private Shared Function DropPaths(e As DragEventArgs) As String()
            If e.Data Is Nothing OrElse Not e.Data.GetDataPresent(DataFormats.FileDrop) Then Return {}
            Return If(TryCast(e.Data.GetData(DataFormats.FileDrop), String()), {})
        End Function
        Protected Overrides Sub OnDragEnter(e As DragEventArgs)
            e.Effect = If(_devices.Current IsNot Nothing AndAlso e.Data IsNot Nothing AndAlso e.Data.GetDataPresent(DataFormats.FileDrop), DragDropEffects.Copy, DragDropEffects.None)
            _drop.Over = e.Effect = DragDropEffects.Copy
            _drop.Invalidate()
            MyBase.OnDragEnter(e)
        End Sub
        Protected Overrides Sub OnDragLeave(e As EventArgs)
            _drop.Over = False
            _drop.Invalidate()
            MyBase.OnDragLeave(e)
        End Sub
        Protected Overrides Sub OnDragDrop(e As DragEventArgs)
            _drop.Over = False
            _drop.Invalidate()
            Dim p As String() = DropPaths(e)
            BeginInvoke(Sub() Send(_devices.Current, p))
            MyBase.OnDragDrop(e)
        End Sub

        Private Sub ChooseFiles()
            If _devices.Current Is Nothing Then
                AddDevice()
                Return
            End If
            Using d As New OpenFileDialog() With {.Multiselect = True, .Title = L("Files to send", "Αρχεία για αποστολή"), .DereferenceLinks = True}
                If d.ShowDialog(Me) = DialogResult.OK Then Send(_devices.Current, d.FileNames)
            End Using
        End Sub
        Private Sub ChooseFolder()
            Using d As New FolderBrowserDialog() With {.Description = L("Folder to send", "Φάκελος για αποστολή"), .UseDescriptionForTitle = True, .ShowNewFolderButton = False}
                If d.ShowDialog(Me) = DialogResult.OK Then Send(_devices.Current, {d.SelectedPath})
            End Using
        End Sub

        Private Sub Send(p As Peer, paths As IEnumerable(Of String))
            If p IsNot Nothing AndAlso paths.Any() Then _center.Node.Send(p, paths)
        End Sub

        ''' <summary>Files from the right-click menu.</summary>
        Public Sub SendFromMenu(paths As String())
            Dim peers As List(Of Peer) = _center.Settings.PeerList()
            Log.Write("From the right-click menu: " & paths.Length)
            ShowUp()
            If peers.Count = 0 Then
                AddDevice()
                peers = _center.Settings.PeerList()
            End If
            If peers.Count = 1 Then
                Send(peers(0), paths)
            ElseIf peers.Count > 1 Then
                Using f As New PickDeviceForm(_center, paths.Length)
                    If f.ShowDialog(Me) = DialogResult.OK Then Send(f.Chosen, paths)
                End Using
            End If
        End Sub

        ' ---- devices and settings ----

        Private Sub AddDevice(Optional install As Boolean = False)
            Using f As New AddDeviceForm(_center, install)
                f.ShowDialog(Me)
                If f.Added IsNot Nothing Then _devices.Selected = f.Added.Id
            End Using
            Texts()
        End Sub

        Private Sub DeviceMenu(p As Peer, at As Point)
            Dim m As New ContextMenuStrip()
            m.Items.Add(L("Remove this device", "Αφαίρεση συσκευής"), Nothing,
                        Sub()
                            If MessageBox.Show(Me, p.Name & L(": it will no longer be able to send files here. Remove it?", ": δεν θα μπορεί πια να στέλνει αρχεία εδώ. Να αφαιρεθεί;"), "FileLeap", MessageBoxButtons.YesNo, MessageBoxIcon.Question) = DialogResult.Yes Then _center.Node.Forget(p)
                        End Sub)
            m.Show(at)
        End Sub

        Private Sub ChangeFolder()
            Dim f As String = FolderPick.Choose(Me, SaveFolder)
            If f Is Nothing Then Return
            _center.Settings.SaveFolder = f
            _center.Settings.Save()
            Texts()
        End Sub

        Private Sub OpenSettings()
            Using f As New SettingsForm(_center)
                If f.ShowDialog(Me) <> DialogResult.OK Then Return
                If f.LanguageChanged Then
                    Lang.Use(_center.Settings.Language)
                    Shell.Refresh(_center.Settings.SendToMenu)        ' the menu speaks the new language too
                End If
            End Using
            Texts()
        End Sub

        ' ---- tray, closing, updates ----

        Private Sub OnEnded(t As Transfer)
            If t.State = TransferState.Cancelled OrElse (Visible AndAlso ContainsFocus) Then Return
            _lastReveal = If(t.Outgoing, "", t.ResultPath)
            _tray.ShowBalloonTip(5000, TransferList.Count(t.Files), TransferList.Status(t), If(t.State = TransferState.Done AndAlso t.FilesFailed = 0, ToolTipIcon.None, ToolTipIcon.Warning))
        End Sub

        Protected Overrides Sub SetVisibleCore(value As Boolean)
            If StartHidden AndAlso Not IsHandleCreated Then
                CreateHandle()
                value = False
            End If
            MyBase.SetVisibleCore(value AndAlso Not StartHidden)
        End Sub
        Protected Overrides Sub OnHandleCreated(e As EventArgs)
            MyBase.OnHandleCreated(e)
            _tray.Visible = True
            BeginInvoke(Async Sub() Await LookForUpdate())
        End Sub
        Protected Overrides Sub OnLoad(e As EventArgs)
            MyBase.OnLoad(e)
            _list.Items = _center.Transfers
            _list.Reload()
            Arrange()
        End Sub
        Protected Overrides Sub OnVisibleChanged(e As EventArgs)
            MyBase.OnVisibleChanged(e)
            _center.Node.Watching = Visible
        End Sub

        Public Sub ShowUp()
            StartHidden = False
            Show()
            If WindowState = FormWindowState.Minimized Then WindowState = FormWindowState.Normal
            Activate()
        End Sub

        Private Sub Quit()
            _quitting = True
            Close()
        End Sub

        Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
            If e.CloseReason = CloseReason.UserClosing AndAlso Not _quitting AndAlso _center.Settings.KeepNextToClock Then
                e.Cancel = True
                Hide()
                Return
            End If
            If e.CloseReason = CloseReason.UserClosing AndAlso _center.IsBusy AndAlso
                MessageBox.Show(L("Files are still on their way. Quit and stop them?", "Μεταφέρονται ακόμα αρχεία. Έξοδος και διακοπή τους;"), "FileLeap", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then
                e.Cancel = True
                _quitting = False
                Return
            End If
            _tray.Visible = False
            _tray.Dispose()
            For Each t In _center.Transfers.Where(Function(x) Not x.IsOver)
                t.Cancel()
            Next
            MyBase.OnFormClosing(e)
        End Sub

        Private Async Function LookForUpdate() As Task
            If Not _center.Settings.CheckUpdates OrElse _checking OrElse _newVersion IsNot Nothing OrElse Environment.TickCount64 < _lastCheck Then Return
            _lastCheck = Environment.TickCount64 + 30 * 60000
            Try
                _newVersion = Await Updater.NewerAsync()
            Catch ex As Exception When TypeOf ex Is Net.Http.HttpRequestException OrElse TypeOf ex Is TaskCanceledException
                _lastCheck = Environment.TickCount64 + 10 * 60000
            End Try
            If _newVersion IsNot Nothing AndAlso Not IsDisposed Then Texts()
        End Function

        Private Async Function InstallUpdate() As Task
            If _checking Then Return
            If _center.IsBusy Then
                MessageBox.Show(Me, L("Wait until the files have arrived, then update.", "Περίμενε να ολοκληρωθεί η μεταφορά και μετά κάνε την ενημέρωση."), "FileLeap")
                Return
            End If
            _checking = True
            Try
                Dim fresh As String = Await Updater.PrepareAsync(_newVersion, Sub(p) SafeBeginInvoke(Me, Sub() _update.Text = L("Downloading ", "Λήψη ") & p & "%"))
                Updater.LaunchSwap(fresh, Not Visible)
                Quit()
            Catch ex As Exception When TypeOf ex Is Net.Http.HttpRequestException OrElse TypeOf ex Is IOException OrElse TypeOf ex Is TaskCanceledException OrElse TypeOf ex Is UnauthorizedAccessException
                Log.Write("Update failed", ex)
                MessageBox.Show(Me, L("The update didn't work: ", "Η ενημέρωση δεν έγινε: ") & ex.Message, "FileLeap", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Finally
                _checking = False
            End Try
            If Not IsDisposed Then Texts()
        End Function

        Friend Sub PretendOnline(f As Func(Of Peer, Boolean))
            _devices.IsOnline = f
        End Sub

        ''' <summary>For the pictures: shows an update without looking for one.</summary>
        Friend Sub PretendUpdate(v As Version)
            _newVersion = v
            _lastCheck = Long.MaxValue
            Texts()
        End Sub
    End Class

End Namespace
