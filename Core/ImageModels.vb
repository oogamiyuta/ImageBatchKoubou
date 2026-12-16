Imports System.IO

''' <summary>
''' 出力形式。KeepOriginal は入力形式に合わせる(GIF/TIFF入力はPNG)。
''' WebP/HEIC は有料版のみ(無料版では選べず、指定されても処理しない)。
''' </summary>
Public Enum OutputImageFormat
    KeepOriginal = 0
    Png = 1
    Jpeg = 2
    Bmp = 3
    WebP = 4
    Heic = 5
End Enum

Public Enum ProcessStatus
    Success = 0
    Skipped = 1
    Failed = 2
End Enum

''' <summary>出力先に同名ファイルがある場合の扱い。いずれも上書きはしない。</summary>
Public Enum CollisionPolicy
    ''' <summary>_1, _2 ... の連番を付けて別名で保存する(既定)。</summary>
    RenameWithSuffix = 0
    ''' <summary>そのファイルだけスキップする。</summary>
    Skip = 1
    ''' <summary>そのファイルだけ失敗として報告する。</summary>
    Fail = 2
End Enum

''' <summary>EXIF等のメタデータの扱い。</summary>
Public Enum MetadataPolicy
    ''' <summary>すべて削除する(既定。GPS位置情報も残らない)。</summary>
    StripAll = 0
    ''' <summary>撮影日時などは残し、GPS位置情報だけ削除する。</summary>
    KeepWithoutGps = 1
    ''' <summary>GPS含めそのまま残す(回転タグは反映済みのため1に直す)。</summary>
    KeepAll = 2
End Enum

''' <summary>一括処理の設定(無料版・共通)。</summary>
Public Class BatchOptions
    ''' <summary>出力幅(px)。0 は「幅を変更しない」。高さは比率維持で決まる。</summary>
    Public Property TargetWidth As Integer = 0
    ''' <summary>元の幅より大きくする拡大を許すか。</summary>
    Public Property AllowUpscale As Boolean = True
    Public Property Format As OutputImageFormat = OutputImageFormat.Png
    ''' <summary>JPEG/WebP品質(1-100)。該当形式の出力のときだけ使う。</summary>
    Public Property JpegQuality As Integer = 85
    ''' <summary>出力先フォルダ。元画像と同じフォルダには出力しない。</summary>
    Public Property OutputFolder As String = ""
    ''' <summary>同名ファイルがある場合の扱い(上書きは常にしない)。</summary>
    Public Property Collision As CollisionPolicy = CollisionPolicy.RenameWithSuffix
    ''' <summary>EXIF回転タグを画像へ反映するか(既定で反映)。</summary>
    Public Property ApplyExifOrientation As Boolean = True
    ''' <summary>メタデータの扱い(既定は全削除でGPSも残らない)。</summary>
    Public Property Metadata As MetadataPolicy = MetadataPolicy.StripAll
    ''' <summary>
    ''' 透過を潰す形式(JPEG/BMP)で背景に使う色(ARGB)。
    ''' 既定は白。PNG/WebPでは透過をそのまま保持する。
    ''' </summary>
    Public Property AlphaBackgroundArgb As Integer = -1 ' 白 (255,255,255)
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

    ' System.Drawing で読み込める入力形式(無料版・共通)。
    ' GIF/TIFF は先頭フレーム(1枚目)だけを処理する。
    ' WebP/HEIC入力は有料版側で追加対応する。
    Private ReadOnly SupportedExtensions As String() =
        {".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff"}

    Public Const SupportedInputText As String = "PNG / JPEG / BMP / GIF / TIFF"
    Public Const SupportedOutputText As String = "PNG / JPEG / BMP"

    Public Function IsSupportedInput(filePath As String) As Boolean
        If String.IsNullOrEmpty(filePath) Then Return False
        Dim ext = Path.GetExtension(filePath).ToLowerInvariant()
        Return SupportedExtensions.Contains(ext)
    End Function

    ''' <summary>WebP/HEIC系の拡張子か(有料版のみ対応)。</summary>
    Public Function IsProOnlyInput(filePath As String) As Boolean
        If String.IsNullOrEmpty(filePath) Then Return False
        Select Case Path.GetExtension(filePath).ToLowerInvariant()
            Case ".webp", ".heic", ".heif"
                Return True
            Case Else
                Return False
        End Select
    End Function

    ''' <summary>KeepOriginal を具体的な出力形式に解決する。</summary>
    Public Function ResolveFormat(format As OutputImageFormat, inputPath As String) As OutputImageFormat
        If format <> OutputImageFormat.KeepOriginal Then Return format
        Select Case Path.GetExtension(inputPath).ToLowerInvariant()
            Case ".jpg", ".jpeg"
                Return OutputImageFormat.Jpeg
            Case ".bmp"
                Return OutputImageFormat.Bmp
            Case ".webp"
                Return OutputImageFormat.WebP
            Case Else
                ' PNG はそのまま。GIF/TIFF/HEIC は出力対応外のため PNG にする。
                ' (HEIC出力は無料で使えるエンコーダが無いため有料版でも行わない)
                Return OutputImageFormat.Png
        End Select
    End Function

    Public Function ExtensionFor(format As OutputImageFormat) As String
        Select Case format
            Case OutputImageFormat.Jpeg
                Return ".jpg"
            Case OutputImageFormat.Bmp
                Return ".bmp"
            Case OutputImageFormat.WebP
                Return ".webp"
            Case OutputImageFormat.Heic
                Return ".heic"
            Case Else
                Return ".png"
        End Select
    End Function

    Public Function DisplayName(format As OutputImageFormat) As String
        Select Case format
            Case OutputImageFormat.KeepOriginal
                Return "元の形式(GIF/TIFF/HEICはPNG)"
            Case OutputImageFormat.Jpeg
                Return "JPEG"
            Case OutputImageFormat.Bmp
                Return "BMP"
            Case OutputImageFormat.WebP
                Return "WebP"
            Case OutputImageFormat.Heic
                Return "HEIC"
            Case Else
                Return "PNG"
        End Select
    End Function

    Public Function CollisionDisplayName(policy As CollisionPolicy) As String
        Select Case policy
            Case CollisionPolicy.Skip
                Return "同名はスキップ"
            Case CollisionPolicy.Fail
                Return "同名は失敗として報告"
            Case Else
                Return "同名は連番(_1, _2)で回避"
        End Select
    End Function

    Public Function MetadataDisplayName(policy As MetadataPolicy) As String
        Select Case policy
            Case MetadataPolicy.KeepWithoutGps
                Return "メタデータを残す(GPSは削除)"
            Case MetadataPolicy.KeepAll
                Return "メタデータを残す(GPS含む)"
            Case Else
                Return "メタデータを削除(GPSも削除)"
        End Select
    End Function

End Module
