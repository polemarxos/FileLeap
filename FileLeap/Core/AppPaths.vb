Option Strict On
Imports System.IO

Namespace FileLeap

    Public Module AppPaths
        ''' <summary>Tests and checks use a folder of their own.</summary>
        Public Property OverrideFolder As String

        Public Function DataFolder() As String
            Dim d As String = If(OverrideFolder, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FileLeap"))
            Directory.CreateDirectory(d)
            Return d
        End Function
    End Module

    ''' <summary>Small log file (cut to the last 256 KB at start). Never holds keys or tokens.</summary>
    Public Module Log
        Private ReadOnly Gate As New Object()
        Private _file As String

        Public Function FilePath() As String
            If _file Is Nothing OrElse Path.GetDirectoryName(_file) <> DataFolder() Then
                _file = Path.Combine(DataFolder(), "log.txt")
                Dim fi As New FileInfo(_file)
                If fi.Exists AndAlso fi.Length > 512 * 1024 Then
                    Dim all As Byte() = File.ReadAllBytes(_file)
                    File.WriteAllBytes(_file, all.AsSpan(all.Length - 256 * 1024).ToArray())
                End If
            End If
            Return _file
        End Function

        Public Sub Write(message As String, Optional ex As Exception = Nothing)
            Try
                Dim line As String = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") & "  " & message
                If ex IsNot Nothing Then line &= " | " & ex.GetType().Name & ": " & ex.Message
                line = line.Replace(vbCr, " ").Replace(vbLf, " ")
                SyncLock Gate
                    File.AppendAllText(FilePath(), line & Environment.NewLine)
                End SyncLock
            Catch
            End Try
        End Sub
    End Module

End Namespace
