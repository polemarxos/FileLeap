Option Strict On
Imports System.Collections.Generic
Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports QRCoder

Namespace FileLeap

    ''' <summary>A question that comes from another device. Closing the window means no.</summary>
    Public Class QuestionForm
        Inherits DialogBase

        Public Property Answer As Boolean

        Private Sub New(title As String, height As Integer, yes As String, no As String)
            MyBase.New(title, 460, height)
            TopMost = True
            ShowInTaskbar = True
            StartPosition = FormStartPosition.CenterScreen
            Dim y As FlatButton = AddButton(yes, ButtonStyle.Primary, 130)
            Dim n As FlatButton = AddButton(no, ButtonStyle.Neutral, 110)
            AddHandler y.Click, Sub()
                                    Answer = True
                                    Close()
                                End Sub
            AddHandler n.Click, Sub() Close()
        End Sub

        Public Shared Function Code(name As String, digits As String) As QuestionForm
            Dim f As New QuestionForm(L("Is it the same code?", "Είναι ο ίδιος κωδικός;"), 290, L("Yes, the same", "Ναι, ο ίδιος"), L("No", "Όχι"))
            f.Place(Text_(L("Look at the screen of ", "Κοίτα την οθόνη: ") & name & L(". If it shows exactly this code, the two devices will be connected.", ". Αν δείχνει ακριβώς αυτόν τον κωδικό, οι δύο συσκευές θα συνδεθούν."), 44), 0, 4, f.ContentWidth)
            Dim d As New Label With {.Text = digits, .Font = Theme.BigFont, .ForeColor = Theme.AccentHover, .TextAlign = ContentAlignment.MiddleCenter, .Height = 60}
            f.Place(d, 0, 54, f.ContentWidth)
            f.Place(Text_(L("If the codes differ, or you didn't start this, choose No.", "Αν οι κωδικοί διαφέρουν ή δεν το ξεκίνησες εσύ, διάλεξε Όχι."), 24), 0, 122, f.ContentWidth)
            Return f
        End Function

        Public Shared Function Receive(name As String, title As String, files As Integer, bytes As Long) As QuestionForm
            Dim f As New QuestionForm(L("Receive files?", "Λήψη αρχείων;"), 230, L("Receive", "Λήψη"), L("Decline", "Άρνηση"))
            f.Place(Text_(name & L(" wants to send you:", " θέλει να σου στείλει:"), 24), 0, 4, f.ContentWidth)
            Dim t As Label = Text_(title & If(files > 1, L(" and more, ", " και άλλα, ") & files & L(" files", " αρχεία"), "") & "  (" & Names.Size(bytes) & ")", 46)
            t.Font = Theme.UiBold
            t.ForeColor = Theme.Text
            f.Place(t, 0, 32, f.ContentWidth)
            Return f
        End Function

        Public Shared Function Text_(s As String, height As Integer) As Label
            Return New Label With {.Text = s, .UseMnemonic = False, .AutoSize = False, .Height = height, .ForeColor = Theme.Muted, .BackColor = Color.Transparent, .Font = Theme.UiFont, .AutoEllipsis = True}
        End Function
    End Class

    ''' <summary>Folder line with a Change button, used by the first window and by Settings.</summary>
    Public Class FolderPick
        Inherits Panel

        Private ReadOnly _box As New TextBox() With {.ReadOnly = True, .TabStop = False}
        Private ReadOnly _change As New FlatButton() With {.Glyph = Theme.IcoFolder, .Width = 118, .Height = 32}

        Public Sub New(folder As String, width_ As Integer)
            Size = New Size(width_, 34)
            BackColor = Theme.Bg
            Theme.StyleInput(_box)
            _box.Location = New Point(0, 4)
            _box.Width = width_ - 128
            _box.Text = folder
            _change.Text = L("Change", "Αλλαγή")
            _change.Location = New Point(width_ - 118, 0)
            Controls.Add(_box)
            Controls.Add(_change)
            AddHandler _change.Click, Sub()
                                          Dim p As String = Choose(FindForm(), _box.Text)
                                          If p IsNot Nothing Then _box.Text = p
                                      End Sub
        End Sub

        Public ReadOnly Property Folder As String
            Get
                Return _box.Text
            End Get
        End Property

        ''' <summary>Asks for a folder that can really be written to. Nothing = no change.</summary>
        Public Shared Function Choose(owner As IWin32Window, current As String) As String
            Using d As New FolderBrowserDialog() With {.Description = L("Where should received files go?", "Πού να μπαίνουν τα αρχεία που λαμβάνεις;"), .UseDescriptionForTitle = True, .ShowNewFolderButton = True}
                Dim start As String = current
                While start <> "" AndAlso Not Directory.Exists(start)
                    start = Path.GetDirectoryName(start)
                End While
                d.SelectedPath = If(start, "")
                If d.ShowDialog(owner) <> DialogResult.OK Then Return Nothing
                If Not CanWrite(d.SelectedPath) Then
                    MessageBox.Show(owner, L("FileLeap can't write in this folder. Choose another one.", "Το FileLeap δεν μπορεί να γράψει σε αυτόν τον φάκελο. Διάλεξε άλλον."), "FileLeap", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                    Return Nothing
                End If
                Return d.SelectedPath
            End Using
        End Function

        Public Shared Function CanWrite(folder As String) As Boolean
            Try
                Directory.CreateDirectory(folder)
                Dim f As String = Path.Combine(folder, ".fileleap-" & Guid.NewGuid().ToString("N"))
                Using s As New FileStream(f, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)
                End Using
                Return True
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is ArgumentException OrElse TypeOf ex Is NotSupportedException
                Return False
            End Try
        End Function
    End Class

    ''' <summary>First start: where files go, and whether FileLeap starts with Windows.</summary>
    Public Class WelcomeForm
        Inherits DialogBase

        Private ReadOnly _folder As FolderPick
        Private ReadOnly _start As New CheckBox()

        Public Sub New(s As AppSettings)
            MyBase.New(L("Welcome to FileLeap", "Καλώς ήρθες στο FileLeap"), 560, 330)
            ShowInTaskbar = True
            StartPosition = FormStartPosition.CenterScreen
            Dim h As Label = Theme.MakeLabel(L("Where should received files go?", "Πού να μπαίνουν τα αρχεία που λαμβάνεις;"), font:=Theme.UiBold)
            Place(h, 0, 6)
            _folder = New FolderPick(If(s.SaveFolder = "", AppSettings.SuggestedFolder(), s.SaveFolder), ContentWidth)
            Place(_folder, 0, 32)
            _start.Text = L("Start FileLeap with Windows", "Εκκίνηση του FileLeap με τα Windows")
            Theme.StyleCheck(_start)
            Place(_start, 0, 88)
            Place(QuestionForm.Text_(L("It waits quietly next to the clock, so your phone can send files at any time. You can change both later in Settings.",
                                       "Περιμένει αθόρυβα δίπλα στο ρολόι, ώστε το κινητό να στέλνει αρχεία όποτε θέλεις. Και τα δύο αλλάζουν αργότερα από τις Ρυθμίσεις."), 44), 20, 114, ContentWidth - 20)
            Dim ok As FlatButton = AddButton(L("Continue", "Συνέχεια"), ButtonStyle.Primary, 130)
            AddHandler ok.Click, Sub()
                                     If Not FolderPick.CanWrite(_folder.Folder) Then
                                         MessageBox.Show(Me, L("FileLeap can't write in this folder. Choose another one.", "Το FileLeap δεν μπορεί να γράψει σε αυτόν τον φάκελο. Διάλεξε άλλον."), "FileLeap", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                                         Return
                                     End If
                                     s.SaveFolder = _folder.Folder
                                     If _start.Checked Then
                                         Shell.StartWithWindows = True
                                         s.KeepNextToClock = True
                                     End If
                                     s.Save()
                                     DialogResult = DialogResult.OK
                                 End Sub
        End Sub
    End Class

    Public Class SettingsForm
        Inherits DialogBase

        Private ReadOnly _center As Center
        Public Property LanguageChanged As Boolean

        Public Sub New(c As Center)
            MyBase.New(L("Settings", "Ρυθμίσεις"), 580, 632)
            _center = c
            Dim s As AppSettings = c.Settings, y As Integer = 2
            Place(Theme.MakeLabel(L("Received files go to", "Τα αρχεία που λαμβάνεις μπαίνουν στον φάκελο"), font:=Theme.UiBold), 0, y)
            Dim folder As New FolderPick(If(s.SaveFolder = "", AppSettings.SuggestedFolder(), s.SaveFolder), ContentWidth)
            Place(folder, 0, y + 26)
            y += 78
            Place(Theme.MakeLabel(L("Name of this PC, as others see it", "Όνομα αυτού του υπολογιστή, όπως το βλέπουν οι άλλοι"), font:=Theme.UiBold), 0, y)
            Dim name As New TextBox With {.Text = s.Name, .MaxLength = 40}
            Theme.StyleInput(name)
            Place(name, 0, y + 28, 260)
            y += 70
            Dim start = Check(L("Start with Windows", "Εκκίνηση με τα Windows"), Shell.StartWithWindows, y)
            Dim keep = Check(L("Closing the window keeps FileLeap next to the clock", "Το κλείσιμο του παραθύρου αφήνει το FileLeap δίπλα στο ρολόι"), s.KeepNextToClock, y)
            Dim ask = Check(L("Ask me before receiving files", "Να ρωτά πριν λάβει αρχεία"), s.AskBefore, y)
            Dim sendTo = Check(L("Send with FileLeap in the right-click menu", "Αποστολή με FileLeap στο δεξί κλικ"), s.SendToMenu, y)
            Dim upd = Check(L("Look for new versions", "Έλεγχος για νέες εκδόσεις"), s.CheckUpdates, y)
            AddHandler start.CheckedChanged, Sub() If start.Checked Then keep.Checked = True
            y += 8
            Dim fw As Shell.FirewallState = Shell.Firewall()
            Place(Theme.MakeLabel(L("Windows Firewall", "Τείχος προστασίας των Windows"), font:=Theme.UiBold), 0, y)
            Dim state As Label = QuestionForm.Text_(FirewallText(fw), 40)
            Place(state, 0, y + 22, ContentWidth - 150)
            Dim allow As New FlatButton With {.Text = L("Allow", "Να επιτρέπεται"), .Size = New Size(136, 32), .Visible = fw <> Shell.FirewallState.Allowed, .Glyph = Theme.IcoShield}
            Place(allow, ContentWidth - 136, y + 20)
            AddHandler allow.Click, Sub()
                                        Shell.AskForFirewall()
                                        fw = Shell.Firewall()
                                        state.Text = FirewallText(fw)
                                        allow.Visible = fw <> Shell.FirewallState.Allowed
                                    End Sub
            y += 72
            Place(Theme.MakeLabel(L("Language", "Γλώσσα"), font:=Theme.UiBold), 0, y + 3)
            Dim lng As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .FlatStyle = FlatStyle.Flat, .BackColor = Theme.Surface2, .ForeColor = Theme.Text}
            lng.Items.AddRange({L("Like Windows", "Όπως τα Windows"), "English", "Ελληνικά"})
            lng.SelectedIndex = If(s.Language = "en", 1, If(s.Language = "el", 2, 0))
            Place(lng, 90, y, 170)
            y += 42
            Dim about As New LinkLabel With {.Text = "FileLeap " & Updater.CurrentVersion().ToString(3) & "  ·  GitHub", .AutoSize = True, .LinkColor = Theme.AccentHover, .ActiveLinkColor = Theme.Text}
            AddHandler about.LinkClicked, Sub() Shell.OpenWeb("https://github.com/" & Updater.Repo)
            Place(about, 0, y)
            Dim logLink As New LinkLabel With {.Text = L("Error log", "Αρχείο σφαλμάτων"), .AutoSize = True, .LinkColor = Theme.AccentHover, .ActiveLinkColor = Theme.Text}
            AddHandler logLink.LinkClicked, Sub() Shell.Reveal(Log.FilePath())
            Place(logLink, 220, y)

            Dim ok As FlatButton = AddButton(L("Save", "Αποθήκευση"), ButtonStyle.Primary, 130)
            Dim no As FlatButton = AddButton(L("Cancel", "Ακύρωση"), ButtonStyle.Neutral, 110)
            AddHandler no.Click, Sub() Close()
            AddHandler ok.Click, Sub()
                                     Dim lang_ As String = {"", "en", "el"}(lng.SelectedIndex)
                                     LanguageChanged = lang_ <> s.Language
                                     s.Language = lang_
                                     s.SaveFolder = folder.Folder
                                     s.Name = Names.DeviceName(name.Text)
                                     s.KeepNextToClock = keep.Checked
                                     s.AskBefore = ask.Checked
                                     s.CheckUpdates = upd.Checked
                                     s.SendToMenu = sendTo.Checked
                                     s.Save()
                                     Try
                                         If start.Checked <> Shell.StartWithWindows Then Shell.StartWithWindows = start.Checked
                                         Shell.SetMenus(sendTo.Checked)
                                     Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException OrElse TypeOf ex Is Runtime.InteropServices.COMException OrElse TypeOf ex Is Security.SecurityException
                                         Log.Write("Windows didn't accept a setting", ex)
                                         MessageBox.Show(Me, L("Windows didn't accept a setting: ", "Τα Windows δεν δέχτηκαν μια ρύθμιση: ") & ex.Message, "FileLeap")
                                     End Try
                                     DialogResult = DialogResult.OK
                                 End Sub
        End Sub

        Private Shared Function FirewallText(f As Shell.FirewallState) As String
            Select Case f
                Case Shell.FirewallState.Allowed : Return L("FileLeap is allowed.", "Το FileLeap επιτρέπεται.")
                Case Shell.FirewallState.Blocked : Return L("FileLeap is blocked. Files from the phone start more slowly.", "Το FileLeap είναι μπλοκαρισμένο. Τα αρχεία από το κινητό ξεκινούν πιο αργά.")
                Case Else : Return L("No rule yet. With one, files from the phone start at once.", "Δεν υπάρχει κανόνας. Με αυτόν, τα αρχεία από το κινητό ξεκινούν αμέσως.")
            End Select
        End Function

        Private Function Check(text_ As String, on_ As Boolean, ByRef y As Integer) As CheckBox
            Dim c As New CheckBox With {.Text = text_, .Checked = on_}
            Theme.StyleCheck(c)
            Place(c, 0, y)
            y += 30
            Return c
        End Function
    End Class

    ''' <summary>Connects a new device: QR code for a phone, or a device nearby that is also in this window.</summary>
    Public Class AddDeviceForm
        Inherits DialogBase

        Private ReadOnly _center As Center
        Private ReadOnly _qr As New PictureBox With {.Size = New Size(236, 236), .SizeMode = PictureBoxSizeMode.StretchImage, .BackColor = Color.White, .Padding = New Padding(4)}
        Private ReadOnly _hint As Label = QuestionForm.Text_("", 62)
        Private ReadOnly _list As New FlowLayoutPanel With {.FlowDirection = FlowDirection.TopDown, .WrapContents = False, .AutoScroll = True, .BackColor = Theme.Surface, .Padding = New Padding(8)}
        Private ReadOnly _status As Label = QuestionForm.Text_("", 44)
        Private ReadOnly _tick As New Timer With {.Interval = 1500}
        Private _shown As String = "?"
        Private _busy As Boolean, _download As Boolean
        Public Property Added As Peer
        Public Const ApkUrl As String = "https://github.com/" & Updater.Repo & "/releases/latest/download/FileLeap.apk"

        ' <param name="install">Starts with the QR code that downloads the Android app.</param>
        Public Sub New(c As Center, Optional install As Boolean = False)
            MyBase.New(L("Add device", "Προσθήκη συσκευής"), 640, 500)
            _center = c
            _download = install
            Place(Theme.MakeLabel(L("Android phone or tablet", "Κινητό ή tablet Android"), font:=Theme.UiBold), 0, 2)
            Place(_qr, 0, 30)
            Place(_hint, 0, 274, 250)
            Dim get_ As New FlatButton With {.Height = 36}
            Place(get_, 0, 342, 236)
            Dim texts = Sub()
                            _hint.Text = If(_download, L("Scan with the phone's camera, open the file it downloads and allow the installation. Then come back here to connect.", "Σκάναρε με την κάμερα του κινητού, άνοιξε το αρχείο που κατεβαίνει και επίτρεψε την εγκατάσταση. Μετά γύρνα εδώ για τη σύνδεση."),
                                                       L("Open FileLeap on the phone, tap Add device and scan this code.", "Άνοιξε το FileLeap στο κινητό, πάτα Προσθήκη συσκευής και σκάναρε τον κωδικό."))
                            get_.Text = If(_download, L("Installed, connect it", "Εγκαταστάθηκε, σύνδεση"), L("Install on Android", "Εγκατάσταση σε Android"))
                            get_.Glyph = If(_download, Theme.IcoCheck, Theme.IcoPhone)
                            ShowQr()
                        End Sub
            AddHandler get_.Click, Sub()
                                             _download = Not _download
                                             texts()
                                         End Sub
            Place(Theme.MakeLabel(L("Nearby devices", "Συσκευές κοντά"), font:=Theme.UiBold), 290, 2)
            _list.Size = New Size(302, 236)
            Place(_list, 290, 30)
            Place(_status, 290, 274, 302)
            Dim done As FlatButton = AddButton(L("Close", "Κλείσιμο"), ButtonStyle.Neutral, 110)
            AddHandler done.Click, Sub() Close()
            c.Node.Visible = True
            texts()
            FillList()
            AddHandler _tick.Tick, Sub()
                                       FillList()
                                       If Not c.Node.Visible AndAlso Not _busy Then Close()       ' five minutes are over
                                   End Sub
            _tick.Start()
            AddHandler c.NearbyChanged, AddressOf FillList
            AddHandler c.QrSpent, AddressOf ShowQr
            AddHandler c.Paired, AddressOf OnPaired
        End Sub

        Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
            _tick.Stop()
            RemoveHandler _center.NearbyChanged, AddressOf FillList
            RemoveHandler _center.QrSpent, AddressOf ShowQr
            RemoveHandler _center.Paired, AddressOf OnPaired
            _center.Node.Visible = False
            MyBase.OnFormClosed(e)
        End Sub

        Private Sub OnPaired(p As Peer)
            Added = p
            Close()
        End Sub

        ''' <summary>What the picture says, for the self test.</summary>
        Friend Property QrText As String = ""

        ''' <summary>Every call makes the code before it invalid, so only when the window opens or the code is spent.</summary>
        Private Sub ShowQr()
            QrText = If(_download, ApkUrl, _center.Node.NewQr())
            Using g As New QRCodeGenerator(), d As QRCodeData = g.CreateQrCode(QrText, QRCodeGenerator.ECCLevel.L)
                Dim old As Image = _qr.Image
                Using m As New MemoryStream(New PngByteQRCode(d).GetGraphic(8))
                    _qr.Image = New Bitmap(m)
                End Using
                old?.Dispose()
            End Using
        End Sub

        Private Sub FillList()
            Dim now As List(Of Nearby) = _center.Node.NearbyList()
            Dim key As String = String.Join("|", now.Select(Function(n) n.Id & n.Name))
            If key = _shown Then Return
            _shown = key
            _list.SuspendLayout()
            For Each c As Control In _list.Controls.Cast(Of Control)().ToList()
                c.Dispose()
            Next
            For Each n In now
                Dim b As New FlatButton With {.Text = n.Name, .Glyph = If(n.Kind = "android", Theme.IcoPhone, Theme.IcoMonitor), .Size = New Size(Theme.Px(Me, 270), Theme.Px(Me, 40)), .Margin = New Padding(0, 0, 0, 8)}
                AddHandler b.Click, Async Sub() Await Connect(n)
                _list.Controls.Add(b)
            Next
            If now.Count = 0 Then
                _list.Controls.Add(New Label With {.AutoSize = True, .MaximumSize = New Size(Theme.Px(Me, 270), 0), .ForeColor = Theme.Muted,
                    .Text = L("Looking... On the other device, open FileLeap and Add device. Both must be on the same Wi-Fi, or this PC on the phone's hotspot.",
                              "Αναζήτηση... Στην άλλη συσκευή άνοιξε το FileLeap και την Προσθήκη συσκευής. Πρέπει να είστε στο ίδιο Wi-Fi ή ο υπολογιστής στο hotspot του κινητού.")})
            End If
            _list.ResumeLayout()
        End Sub

        Private Async Function Connect(n As Nearby) As Task
            If _busy Then Return
            _busy = True
            _status.ForeColor = Theme.Muted
            _status.Text = L("Connecting with ", "Σύνδεση με: ") & n.Name & "..."
            Try
                Await Task.Run(Sub() _center.Node.PairWith(n))
            Catch ex As ProtocolException
                If Not IsDisposed Then
                    _status.ForeColor = Theme.Red
                    _status.Text = Explain(ex.Code)
                End If
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is ObjectDisposedException
                If Not IsDisposed Then
                    _status.ForeColor = Theme.Red
                    _status.Text = Explain("")
                End If
            Finally
                _busy = False
            End Try
        End Function
    End Class

    ''' <summary>Which device, when files came from the right-click menu and there are several.</summary>
    Public Class PickDeviceForm
        Inherits DialogBase
        Public Property Chosen As Peer
        Public Sub New(c As Center, count As Integer)
            MyBase.New(L("Send to which device?", "Σε ποια συσκευή;"), 380, 150 + 48 * Math.Min(6, c.Settings.PeerList().Count))
            TopMost = True
            StartPosition = FormStartPosition.CenterScreen
            Dim y As Integer = 4
            For Each p In c.Settings.PeerList().OrderByDescending(AddressOf c.Node.IsOnline).Take(6)
                Dim b As New FlatButton With {.Text = p.Name, .Glyph = If(p.Kind = "android", Theme.IcoPhone, Theme.IcoMonitor), .Height = 40}
                AddHandler b.Click, Sub()
                                        Chosen = p
                                        DialogResult = DialogResult.OK
                                    End Sub
                Place(b, 0, y, ContentWidth)
                y += 48
            Next
            AddHandler AddButton(L("Cancel", "Ακύρωση"), ButtonStyle.Neutral, 110).Click, Sub() Close()
        End Sub
    End Class

End Namespace
