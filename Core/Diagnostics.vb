Imports System.IO
Imports System.Text

Public Module Diagnostics

    ''' <summary>クラッシュログを一時フォルダへ保存し、パスを返す(失敗時は空文字)。</summary>
    Public Function SaveCrashLog(ex As Exception) As String
        Try
            Dim dir = Path.Combine(Path.GetTempPath(), "ImageBatchKoubou")
            Directory.CreateDirectory(dir)
            Dim logPath = Path.Combine(dir,
                $"crash-{DateTime.Now:yyyyMMdd-HHmmss}.log")
            File.WriteAllText(logPath,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}{vbLf}{ex}",
                New UTF8Encoding(False))
            Return logPath
        Catch
            Return ""
        End Try
    End Function

End Module
