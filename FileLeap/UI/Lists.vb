Option Strict On
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Linq
Imports System.Windows.Forms

Namespace FileLeap

    ''' <summary>Base of the drawn controls: smooth, no flicker, with areas that can be clicked.</summary>
    Public MustInherit Class DrawnControl
        Inherits Control

        Protected ReadOnly Areas As New List(Of (Box As Rectangle, Act As Action, Name As String))
        Protected Hover As Integer = -1
        Private ReadOnly _tip As New ToolTip()

        Public Sub New()
            SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.UserPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            BackColor = Theme.Bg
            ForeColor = Theme.Text
        End Sub

        Protected Function Px(v As Integer) As Integer
            Return Theme.Px(Me, v)
        End Function

        Protected Sub Box(g As Graphics, r As Rectangle, fill As Color, Optional line As Color = Nothing, Optional radius As Integer = 10, Optional dash As Boolean = False)
            Using p As GraphicsPath = Theme.RoundRect(New RectangleF(r.X + 0.5F, r.Y + 0.5F, r.Width - 1, r.Height - 1), Px(radius)), b As New SolidBrush(fill)
                g.FillPath(b, p)
                If line.A > 0 Then
                    Using pen As New Pen(line, If(dash, Px(2), 1))
                        If dash Then pen.DashPattern = {4.0F, 3.0F}
                        g.DrawPath(pen, p)
                    End Using
                End If
            End Using
        End Sub

        Protected Shared Sub Write(g As Graphics, text As String, font As Font, r As Rectangle, c As Color, Optional flags As TextFormatFlags = TextFormatFlags.Left)
            TextRenderer.DrawText(g, text, font, r, c, flags Or TextFormatFlags.NoPadding Or TextFormatFlags.NoPrefix Or TextFormatFlags.EndEllipsis Or
                If((flags And TextFormatFlags.WordBreak) = 0, TextFormatFlags.SingleLine Or TextFormatFlags.VerticalCenter, TextFormatFlags.Default))
        End Sub

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            Dim i As Integer = Areas.FindLastIndex(Function(a) a.Box.Contains(e.Location))
            If i <> Hover Then
                Hover = i
                Cursor = If(i >= 0, Cursors.Hand, Cursors.Default)
                _tip.SetToolTip(Me, If(i >= 0, Areas(i).Name, ""))
                Invalidate()
            End If
            MyBase.OnMouseMove(e)
        End Sub
        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            Hover = -1
            Invalidate()
            MyBase.OnMouseLeave(e)
        End Sub
        Protected Overrides Sub OnMouseClick(e As MouseEventArgs)
            MyBase.OnMouseClick(e)
            Dim i As Integer = Areas.FindLastIndex(Function(a) a.Box.Contains(e.Location))
            If i >= 0 AndAlso e.Button = MouseButtons.Left Then Areas(i).Act()
        End Sub
    End Class

    ''' <summary>The user's devices, one next to the other.</summary>
    Public Class DeviceStrip
        Inherits DrawnControl

        Public Property Peers As New List(Of Peer)
        Public Property Selected As String = ""
        Public IsOnline As Func(Of Peer, Boolean) = Function(p) False
        Public Event Chosen()
        Public Event MenuFor(p As Peer, at As Point)

        Public ReadOnly Property Current As Peer
            Get
                Return If(Peers.Find(Function(p) p.Id = Selected), Peers.FirstOrDefault())
            End Get
        End Property

        Public Function Rows(width As Integer) As Integer
            Return Math.Max(1, (Peers.Count + PerRow(width) - 1) \ PerRow(width))
        End Function
        Private Function PerRow(width As Integer) As Integer
            Return Math.Max(1, (width + Px(10)) \ (Px(210) + Px(10)))
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.SmoothingMode = SmoothingMode.AntiAlias
            Areas.Clear()
            Dim n As Integer = PerRow(Width)
            For i As Integer = 0 To Peers.Count - 1
                Dim p As Peer = Peers(i)
                Dim r As New Rectangle((i Mod n) * Px(220), (i \ n) * Px(66), Px(210), Px(56))
                Dim sel As Boolean = Current Is p, online As Boolean = IsOnline(p)
                Box(g, r, If(sel, Theme.Blend(Theme.Surface, Theme.Accent, 0.28), If(Hover = Areas.Count, Theme.Surface2, Theme.Surface)), If(sel, Theme.AccentHover, Theme.Border))
                Write(g, If(p.Kind = "android", Theme.IcoPhone, Theme.IcoMonitor), Theme.IconFontBig, New Rectangle(r.X + Px(14), r.Y, Px(28), r.Height), If(online, Theme.Text, Theme.Muted))
                Write(g, p.Name, Theme.UiBold, New Rectangle(r.X + Px(50), r.Y + Px(9), r.Width - Px(82), Px(20)), Theme.Text)
                Using b As New SolidBrush(If(online, Theme.Green, Theme.Muted))
                    g.FillEllipse(b, r.X + Px(50), r.Y + Px(36), Px(7), Px(7))
                End Using
                Write(g, If(online, L("Ready", "Έτοιμο"), L("Not found now", "Δεν βρέθηκε τώρα")), Theme.SmallFont, New Rectangle(r.X + Px(62), r.Y + Px(30), r.Width - Px(94), Px(18)), Theme.Muted)
                Areas.Add((r, Sub()
                                  Selected = p.Id
                                  Invalidate()
                                  RaiseEvent Chosen()
                              End Sub, ""))
                Dim m As New Rectangle(r.Right - Px(34), r.Y + Px(12), Px(28), Px(32))
                If Hover = Areas.Count Then Box(g, m, Theme.Surface3, radius:=6)
                Write(g, Theme.IcoMore, Theme.IconFont, m, Theme.Muted, TextFormatFlags.HorizontalCenter)
                Areas.Add((m, Sub() RaiseEvent MenuFor(p, PointToScreen(New Point(m.Left, m.Bottom))), L("More", "Περισσότερα")))
            Next
        End Sub
    End Class

    ''' <summary>The place to drop files on. Also a button.</summary>
    Public Class DropZone
        Inherits DrawnControl

        Public Property Over As Boolean
        Public Property Line1 As String = ""
        Public Property Line2 As String = ""
        Private ReadOnly _picture As Bitmap = Theme.AppImage(64)

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.SmoothingMode = SmoothingMode.AntiAlias
            g.InterpolationMode = InterpolationMode.HighQualityBicubic
            Areas.Clear()
            Box(g, ClientRectangle, If(Over, Theme.Blend(Theme.Surface, Theme.Accent, 0.3), Theme.Surface), If(Over, Theme.AccentHover, Theme.Border), 14, True)
            Dim s As Integer = Px(56), y As Integer = Math.Max(Px(8), (Height - Px(178)) \ 2)
            If _picture IsNot Nothing Then g.DrawImage(_picture, (Width - s) \ 2, y, s, s)
            Write(g, Line1, Theme.TitleFont, New Rectangle(Px(12), y + s + Px(8), Width - Px(24), Px(28)), Theme.Text, TextFormatFlags.HorizontalCenter)
            Write(g, Line2, Theme.UiFont, New Rectangle(Px(12), y + s + Px(36), Width - Px(24), Px(22)), Theme.Muted, TextFormatFlags.HorizontalCenter)
        End Sub
        ''' <summary>Top of the buttons, which are ordinary controls.</summary>
        Public Function ButtonsTop() As Integer
            Return Math.Max(Px(8), (Height - Px(178)) \ 2) + Px(56 + 72)
        End Function
    End Class

    Public Class TransferList
        Inherits DrawnControl

        <System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet:=System.Runtime.InteropServices.CharSet.Unicode)>
        Private Shared Function SetWindowTheme(h As IntPtr, name As String, ids As String) As Integer
        End Function

        Public Property Items As New List(Of Transfer)
        Private ReadOnly _bar As New VScrollBar() With {.Dock = DockStyle.Right, .Visible = False}

        Public Sub New()
            Controls.Add(_bar)
            AddHandler _bar.HandleCreated, Sub() SetWindowTheme(_bar.Handle, "DarkMode_Explorer", Nothing)
            AddHandler _bar.ValueChanged, Sub() Invalidate()
        End Sub

        Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
            If _bar.Visible Then _bar.Value = Math.Clamp(_bar.Value - e.Delta \ 2, 0, Math.Max(0, _bar.Maximum - _bar.LargeChange + 1))
            MyBase.OnMouseWheel(e)
        End Sub

        Public Sub Reload()
            Dim all As Integer = Items.Count * Px(70)
            _bar.Visible = all > Height
            If _bar.Visible Then
                _bar.Maximum = all
                _bar.LargeChange = Math.Max(1, Height)
                _bar.Value = Math.Min(_bar.Value, Math.Max(0, all - Height))
            Else
                _bar.Value = 0
            End If
            Invalidate()
        End Sub
        Protected Overrides Sub OnResize(e As EventArgs)
            MyBase.OnResize(e)
            If _bar IsNot Nothing Then Reload()
        End Sub

        ''' <summary>How many files: names of files are not shown in the list or in notifications.</summary>
        Public Shared Function Count(files As Integer) As String
            Return If(files = 0, L("Files", "Αρχεία"), If(files = 1, L("1 file", "1 αρχείο"), files & L(" files", " αρχεία")))
        End Function

        Public Shared Function Status(t As Transfer) As String
            Dim name As String = t.Peer.Name
            Select Case t.State
                Case TransferState.Connecting : Return L("Looking for ", "Αναζήτηση: ") & name & "..."
                Case TransferState.Asking : Return L("Waiting for ", "Αναμονή απάντησης: ") & name & "..."
                Case TransferState.Reconnecting : Return L("Connection lost. It continues by itself when the Wi-Fi is back.", "Χάθηκε η σύνδεση. Συνεχίζει μόνο του όταν επανέλθει το Wi-Fi.")
                Case TransferState.Running
                    Dim s As String = Names.Size(t.Done) & L(" of ", " από ") & Names.Size(t.Total)
                    If t.Speed > 1000 Then
                        s &= "  ·  " & Names.Size(CLng(t.Speed)) & "/s"
                        Dim left As Integer = CInt(Math.Min(359999, (t.Total - t.Done) / t.Speed))
                        If left >= 2 Then s &= "  ·  " & If(left < 60, left & L(" s", " δ"), If(left < 3600, left \ 60 & L(" min", " λεπτά"), left \ 3600 & L(" h ", " ώ ") & (left \ 60) Mod 60 & L(" min", " λεπτά")))
                    End If
                    Return s
                Case TransferState.Done
                    Dim s As String = If(t.Outgoing, L("Sent to ", "Στάλθηκε: "), L("Received from ", "Ήρθε από: ")) & name & "  ·  " & Names.Size(t.Total)
                    If t.FilesFailed > 0 Then s &= "  ·  " & t.FilesFailed & L(" could not be read", " δεν διαβάστηκαν")
                    Return s
                Case TransferState.Cancelled : Return L("Cancelled", "Ακυρώθηκε")
                Case Else : Return Explain(t.Error)
            End Select
        End Function

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            Dim g As Graphics = e.Graphics
            g.SmoothingMode = SmoothingMode.AntiAlias
            Areas.Clear()
            Dim w As Integer = Width - If(_bar.Visible, _bar.Width + Px(6), 0)
            If Items.Count = 0 Then
                Write(g, L("What you send and receive shows up here.", "Εδώ θα βλέπεις ό,τι στέλνεις και ό,τι λαμβάνεις."), Theme.UiFont, New Rectangle(0, 0, w, Math.Min(Height, Px(60))), Theme.Muted, TextFormatFlags.HorizontalCenter)
                Return
            End If
            For i As Integer = 0 To Items.Count - 1
                Dim t As Transfer = Items(i)
                Dim r As New Rectangle(0, i * Px(70) - _bar.Value, w, Px(62))
                If r.Bottom < 0 OrElse r.Top > Height Then Continue For
                Box(g, r, Theme.Surface)
                Dim bad As Boolean = t.State = TransferState.Failed OrElse t.FilesFailed > 0
                Dim c As Color = If(bad, Theme.Red, If(t.State = TransferState.Done, Theme.Green, If(t.State = TransferState.Reconnecting, Theme.Amber, Theme.AccentHover)))
                Write(g, If(t.State = TransferState.Done AndAlso Not bad, Theme.IcoCheck, If(t.Outgoing, Theme.IcoUp, Theme.IcoDown)), Theme.IconFontBig, New Rectangle(r.X + Px(16), r.Y, Px(26), r.Height), c)
                Dim canOpen As Boolean = Not t.Outgoing AndAlso t.State = TransferState.Done AndAlso t.ResultPath <> ""
                Dim right As Integer = If(canOpen OrElse Not t.IsOver, Px(104), Px(16))
                Dim title As String = Count(t.Files)
                Dim running As Boolean = t.State = TransferState.Running OrElse t.State = TransferState.Reconnecting
                Write(g, title, Theme.UiBold, New Rectangle(r.X + Px(54), r.Y + Px(If(running, 7, 11)), r.Width - Px(54) - right, Px(20)), Theme.Text)
                Write(g, Status(t), Theme.SmallFont, New Rectangle(r.X + Px(54), r.Y + Px(If(running, 27, 32)), r.Width - Px(54) - right, Px(18)), If(bad, Theme.Red, Theme.Muted))
                If running Then
                    Dim b As New Rectangle(r.X + Px(54), r.Y + Px(49), r.Width - Px(54) - right, Px(5))
                    Box(g, b, Theme.Surface3, radius:=3)
                    Dim part As Integer = CInt(b.Width * If(t.Total > 0, t.Done / t.Total, 1))
                    If part >= b.Height Then Box(g, New Rectangle(b.X, b.Y, part, b.Height), c, radius:=3)
                End If
                If right > Px(16) Then
                    Dim o As New Rectangle(r.Right - Px(92), r.Y + Px(15), Px(78), Px(32))
                    Box(g, o, If(Hover = Areas.Count, Theme.Surface3, Theme.Surface2), radius:=8)
                    Write(g, If(canOpen, L("Show", "Εμφάνιση"), L("Cancel", "Ακύρωση")), Theme.SmallFont, o, Theme.Text, TextFormatFlags.HorizontalCenter)
                    Areas.Add((o, If(canOpen, Sub() Shell.Reveal(t.ResultPath), Sub() t.Cancel()), ""))
                End If
            Next
        End Sub
    End Class

End Namespace
