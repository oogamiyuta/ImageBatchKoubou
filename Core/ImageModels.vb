Imports System.IO

''' <summary>出力形式。KeepOriginal は入力形式に合わせる(GIF/TIFF入力はPNG)。</summary>
Public Enum OutputImageFormat
    KeepOriginal = 0
    Png = 1
    Jpeg = 2
    Bmp = 3
End Enum

Public Enum ProcessStatus
    Success = 0
    Skipped = 1
    Failed = 2
End Enum

''' <summary>一括処理の設定(無料版)。</summary>
Public Class BatchOptions
    ''' <summary>出力幅(px)。0 は「幅を変更しない」。高さは比率維持で決まる。</summary>
    Public Property TargetWidth As Integer = 0
    ''' <summary>元の幅より大きくする拡大を許すか。</summary>
    Public Property AllowUpscale As Boolean = True
    Public Property Format As OutputImageFormat = OutputImageFormat.Png
    ''' <summary>JPEG品質(1-100)。JPEG出力のときだけ使う。</summary>
    Public Property JpegQuality As Integer = 85
    ''' <summary>出力先フォルダ。元画像と同じフォルダには出力しない。</summary>
    Public Property OutputFolder As String = ""
End Class

''' <summary>1ファイル分の処理結果。</summary>
Public Class ProcessResult
    Public Property InputPath As String = ""
    Public Property OutputPath As String = ""
    Public Property Status As ProcessStatus = ProcessStatus.Failed
    Public Property Message As String = ""
    Public Property InputWidth As Integer
    Public Property InputHeight As Integer
    Public Property OutputWidth As Integer
    Public Property OutputHeight As Integer

    Public ReadOnly Property StatusText As String
        Get
            Select Case Status
                Case ProcessStatus.Success
                    Return "成功"
                Case ProcessStatus.Skipped
                    Return "スキップ"
                Case Else
                    Return "失敗"
            End Select
        End Get
    End Property
End Class

Public Module FormatHelper

    ' System.Drawing で読み込める入力形式に限定する。
    ' GIF/TIFF は先頭フレーム(1枚目)だけを処理する。
    Private ReadOnly SupportedExtensions As String() =
        {".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff"}

    Public Const SupportedInputText As String = "PNG / JPEG / BMP / GIF / TIFF"
    Public Const SupportedOutputText As String = "PNG / JPEG / BMP"

    Public Function IsSupportedInput(filePath As String) As Boolean
        If String.IsNullOrEmpty(filePath) Then Return False
        Dim ext = Path.GetExtension(filePath).ToLowerInvariant()
        Return SupportedExtensions.Contains(ext)
    End Function

    ''' <summary>KeepOriginal を具体的な出力形式に解決する。</summary>
    Public Function ResolveFormat(format As OutputImageFormat, inputPath As String) As OutputImageFormat
        If format <> OutputImageFormat.KeepOriginal Then Return format
        Select Case Path.GetExtension(inputPath).ToLowerInvariant()
            Case ".jpg", ".jpeg"
                Return OutputImageFormat.Jpeg
            Case ".bmp"
                Return OutputImageFormat.Bmp
            Case Else
                ' PNG はそのまま。GIF/TIFF は出力対応外のため PNG にする。
                Return OutputImageFormat.Png
        End Select
    End Function

    Public Function ExtensionFor(format As OutputImageFormat) As String
        Select Case format
            Case OutputImageFormat.Jpeg
                Return ".jpg"
            Case OutputImageFormat.Bmp
                Return ".bmp"
            Case Else
                Return ".png"
        End Select
    End Function

    Public Function DisplayName(format As OutputImageFormat) As String
        Select Case format
            Case OutputImageFormat.KeepOriginal
                Return "元の形式(GIF/TIFFはPNG)"
            Case OutputImageFormat.Jpeg
                Return "JPEG"
            Case OutputImageFormat.Bmp
                Return "BMP"
            Case Else
                Return "PNG"
        End Select
    End Function

End Module
