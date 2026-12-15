Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.IO

''' <summary>
''' 画像の一括リサイズ・形式変換。元画像は読み取りのみで、一切変更しない。
''' 出力先が元画像と同じフォルダの場合は安全のためスキップする。
''' 対応外の入力形式は明示してスキップする。
''' </summary>
Public Module ImageProcessor

    ''' <summary>幅指定・比率維持で出力寸法を決める。targetWidth=0 は変更なし。</summary>
    Public Function ComputeResizedSize(originalWidth As Integer, originalHeight As Integer,
                                       targetWidth As Integer, allowUpscale As Boolean) As Size
        If originalWidth <= 0 OrElse originalHeight <= 0 Then
            Return New Size(Math.Max(1, originalWidth), Math.Max(1, originalHeight))
        End If
        If targetWidth <= 0 Then Return New Size(originalWidth, originalHeight)
        If Not allowUpscale AndAlso targetWidth >= originalWidth Then
            Return New Size(originalWidth, originalHeight)
        End If
        Dim newHeight = CInt(Math.Round(originalHeight * CDbl(targetWidth) / originalWidth))
        Return New Size(targetWidth, Math.Max(1, newHeight))
    End Function

    ''' <summary>
    ''' ファイルをロックせずに Bitmap として読み込む(元ファイルは変更しない)。
    ''' 壊れた画像では例外が飛ぶ。
    ''' </summary>
    Public Function LoadBitmap(filePath As String) As Bitmap
        Dim bytes = File.ReadAllBytes(filePath)
        Using ms As New MemoryStream(bytes)
            Using img = Image.FromStream(ms)
                Dim bmp As New Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb)
                Using g = Graphics.FromImage(bmp)
                    g.DrawImage(img, 0, 0, img.Width, img.Height)
                End Using
                Return bmp
            End Using
        End Using
    End Function

    ''' <summary>高品質補間でリサイズした新しい Bitmap を返す(同じ寸法なら複製)。</summary>
    Public Function ResizeBitmap(source As Bitmap, size As Size) As Bitmap
        Dim bmp As New Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb)
        Using g = Graphics.FromImage(bmp)
            g.InterpolationMode = InterpolationMode.HighQualityBicubic
            g.SmoothingMode = SmoothingMode.HighQuality
            g.PixelOffsetMode = PixelOffsetMode.HighQuality
            g.DrawImage(source, 0, 0, size.Width, size.Height)
        End Using
        Return bmp
    End Function

    ''' <summary>
    ''' Bitmap を保存する。format は解決済み(Png/Jpeg/Bmp)であること。
    ''' JPEG は透過部分を白で埋め、品質(1-100)を反映する。
    ''' </summary>
    Public Sub SaveBitmap(bmp As Bitmap, outputPath As String,
                          format As OutputImageFormat, jpegQuality As Integer)
        Select Case format
            Case OutputImageFormat.Jpeg
                Using flat As New Bitmap(bmp.Width, bmp.Height, PixelFormat.Format24bppRgb)
                    Using g = Graphics.FromImage(flat)
                        g.Clear(Color.White)
                        g.DrawImage(bmp, 0, 0, bmp.Width, bmp.Height)
                    End Using
                    Dim codec = ImageCodecInfo.GetImageEncoders().
                        First(Function(c) c.FormatID = ImageFormat.Jpeg.Guid)
                    Using params As New EncoderParameters(1)
                        params.Param(0) = New EncoderParameter(
                            Encoder.Quality, CLng(Math.Max(1, Math.Min(100, jpegQuality))))
                        flat.Save(outputPath, codec, params)
                    End Using
                End Using
            Case OutputImageFormat.Bmp
                bmp.Save(outputPath, ImageFormat.Bmp)
            Case Else
                bmp.Save(outputPath, ImageFormat.Png)
        End Select
    End Sub

    ''' <summary>同名ファイルがある場合は _1, _2 ... を付けて上書きを避ける。</summary>
    Public Function UniqueOutputPath(folder As String, fileName As String) As String
        Dim candidate = Path.Combine(folder, fileName)
        If Not File.Exists(candidate) Then Return candidate
        Dim baseName = Path.GetFileNameWithoutExtension(fileName)
        Dim ext = Path.GetExtension(fileName)
        Dim i = 1
        Do
            candidate = Path.Combine(folder, $"{baseName}_{i}{ext}")
            i += 1
        Loop While File.Exists(candidate)
        Return candidate
    End Function

    ''' <summary>出力先が入力と同じフォルダかどうか(元画像保護の判定)。</summary>
    Public Function IsSameFolder(inputPath As String, outputFolder As String) As Boolean
        If String.IsNullOrEmpty(inputPath) OrElse String.IsNullOrEmpty(outputFolder) Then
            Return False
        End If
        Dim inputDir = Path.GetFullPath(Path.GetDirectoryName(inputPath)).
            TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        Dim outputDir = Path.GetFullPath(outputFolder).
            TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        Return String.Equals(inputDir, outputDir, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>設定の妥当性確認。問題があれば理由、なければ空文字。</summary>
    Public Function ValidateOptions(options As BatchOptions) As String
        If options Is Nothing Then Return "設定がありません。"
        If String.IsNullOrWhiteSpace(options.OutputFolder) Then
            Return "出力先フォルダを指定してください。"
        End If
        If options.TargetWidth < 0 Then Return "出力幅は0以上で指定してください(0は変更なし)。"
        If options.JpegQuality < 1 OrElse options.JpegQuality > 100 Then
            Return "JPEG品質は1-100で指定してください。"
        End If
        Return ""
    End Function

    ''' <summary>
    ''' 1ファイルを処理する。outputFileName を指定するとその名前で出力する
    ''' (拡張子は形式に合わせて付け替える)。postProcess は保存前に
    ''' リサイズ済み Bitmap へ追加加工をするための汎用フック。
    ''' </summary>
    Public Function ProcessOne(inputPath As String, options As BatchOptions,
                               Optional outputFileName As String = Nothing,
                               Optional postProcess As Action(Of Bitmap) = Nothing) As ProcessResult
        Dim result As New ProcessResult With {.InputPath = inputPath}
        Dim validation = ValidateOptions(options)
        If validation <> "" Then
            result.Status = ProcessStatus.Failed
            result.Message = validation
            Return result
        End If
        If Not File.Exists(inputPath) Then
            result.Status = ProcessStatus.Failed
            result.Message = "入力ファイルが見つかりません。"
            Return result
        End If
        If Not FormatHelper.IsSupportedInput(inputPath) Then
            result.Status = ProcessStatus.Skipped
            result.Message = $"対応外の形式のためスキップしました(対応入力: {FormatHelper.SupportedInputText})。"
            Return result
        End If
        If IsSameFolder(inputPath, options.OutputFolder) Then
            result.Status = ProcessStatus.Skipped
            result.Message = "元画像と同じフォルダへの出力は、元画像保護のためスキップしました。別の出力先を指定してください。"
            Return result
        End If

        Try
            Directory.CreateDirectory(options.OutputFolder)
            Using source = LoadBitmap(inputPath)
                result.InputWidth = source.Width
                result.InputHeight = source.Height
                Dim size = ComputeResizedSize(source.Width, source.Height,
                                              options.TargetWidth, options.AllowUpscale)
                Using resized = ResizeBitmap(source, size)
                    If postProcess IsNot Nothing Then postProcess(resized)
                    Dim resolved = FormatHelper.ResolveFormat(options.Format, inputPath)
                    Dim name = If(String.IsNullOrWhiteSpace(outputFileName),
                                  Path.GetFileNameWithoutExtension(inputPath),
                                  Path.GetFileNameWithoutExtension(outputFileName)) &
                               FormatHelper.ExtensionFor(resolved)
                    Dim outputPath = UniqueOutputPath(options.OutputFolder, name)
                    SaveBitmap(resized, outputPath, resolved, options.JpegQuality)
                    result.OutputPath = outputPath
                    result.OutputWidth = resized.Width
                    result.OutputHeight = resized.Height
                    result.Status = ProcessStatus.Success
                    result.Message = $"{source.Width}x{source.Height} -> {resized.Width}x{resized.Height} ({FormatHelper.DisplayName(resolved)})"
                End Using
            End Using
        Catch ex As Exception
            result.Status = ProcessStatus.Failed
            result.Message = $"処理に失敗しました: {ex.Message}"
        End Try
        Return result
    End Function

    ''' <summary>複数ファイルを順に処理する。progress は (完了数, 全体数)。</summary>
    Public Function ProcessMany(inputs As IEnumerable(Of String), options As BatchOptions,
                                Optional progress As Action(Of Integer, Integer) = Nothing) As List(Of ProcessResult)
        Dim list = inputs.ToList()
        Dim results As New List(Of ProcessResult)()
        For i = 0 To list.Count - 1
            results.Add(ProcessOne(list(i), options))
            If progress IsNot Nothing Then progress(i + 1, list.Count)
        Next
        Return results
    End Function

End Module
