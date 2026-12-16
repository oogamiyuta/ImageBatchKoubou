Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.IO

''' <summary>
''' 画像の一括リサイズ・形式変換。元画像は読み取りのみで、一切変更しない。
''' 出力先が元画像と同じフォルダの場合は安全のためスキップする。
''' 同名ファイルは上書きせず、CollisionPolicy に従って連番回避/スキップ/失敗にする。
''' EXIF回転は既定で画像へ反映し、メタデータは既定で全削除(GPSも残さない)。
''' </summary>
Public Module ImageProcessor

    ' EXIFタグID
    Public Const TagOrientation As Integer = &H112
    Private Const TagGpsIfdPointer As Integer = &H8825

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
    ''' EXIF回転タグがあれば既定で画像へ反映する(反映後はタグを1に直す)。
    ''' 壊れた画像では例外が飛ぶ。
    ''' </summary>
    Public Function LoadBitmap(filePath As String,
                               Optional applyExifOrientation As Boolean = True) As Bitmap
        Dim bytes = File.ReadAllBytes(filePath)
        Using ms As New MemoryStream(bytes)
            Using img = Image.FromStream(ms)
                Dim bmp As Bitmap
                If IsIndexedFormat(img.PixelFormat) Then
                    ' インデックス形式(GIF等)は描画コピーし、メタデータだけ引き継ぐ
                    bmp = New Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb)
                    Using g = Graphics.FromImage(bmp)
                        g.DrawImage(img, 0, 0, img.Width, img.Height)
                    End Using
                    CopyPropertyItems(img, bmp, MetadataPolicy.KeepAll, False)
                Else
                    bmp = DirectCast(img.Clone(), Bitmap)
                    ' Clone直後のメタデータは元画像の寿命に依存する場合があるため、
                    ' 値を複製して独立させる(元ストリームを閉じても読めるように)
                    Dim items = img.PropertyItems
                    For Each item In items
                        If IsThumbnailTag(item.Id) Then Continue For
                        Try
                            If item.Value IsNot Nothing Then
                                item.Value = DirectCast(item.Value.Clone(), Byte())
                                item.Len = item.Value.Length
                            End If
                            bmp.SetPropertyItem(item)
                        Catch
                        End Try
                    Next
                End If
                If applyExifOrientation Then ApplyOrientation(bmp)
                Return bmp
            End Using
        End Using
    End Function

    Private Function IsIndexedFormat(format As PixelFormat) As Boolean
        Return format = PixelFormat.Format1bppIndexed OrElse
               format = PixelFormat.Format4bppIndexed OrElse
               format = PixelFormat.Format8bppIndexed OrElse
               format = PixelFormat.Undefined OrElse
               format = PixelFormat.DontCare
    End Function

    ''' <summary>EXIF回転タグ(1-8)を画像へ反映し、タグを1(回転なし)に直す。</summary>
    Public Sub ApplyOrientation(bmp As Bitmap)
        Dim orientation = GetOrientation(bmp)
        Select Case orientation
            Case 2 : bmp.RotateFlip(RotateFlipType.RotateNoneFlipX)
            Case 3 : bmp.RotateFlip(RotateFlipType.Rotate180FlipNone)
            Case 4 : bmp.RotateFlip(RotateFlipType.Rotate180FlipX)
            Case 5 : bmp.RotateFlip(RotateFlipType.Rotate90FlipX)
            Case 6 : bmp.RotateFlip(RotateFlipType.Rotate90FlipNone)
            Case 7 : bmp.RotateFlip(RotateFlipType.Rotate270FlipX)
            Case 8 : bmp.RotateFlip(RotateFlipType.Rotate270FlipNone)
            Case Else : Return
        End Select
        SetOrientationTag(bmp, 1)
    End Sub

    Public Function GetOrientation(img As Image) As Integer
        Try
            If Not img.PropertyIdList.Contains(TagOrientation) Then Return 1
            Dim item = img.GetPropertyItem(TagOrientation)
            If item Is Nothing OrElse item.Value Is Nothing OrElse item.Value.Length < 2 Then
                Return 1
            End If
            Return BitConverter.ToUInt16(item.Value, 0)
        Catch
            Return 1
        End Try
    End Function

    Private Sub SetOrientationTag(img As Image, value As Integer)
        Try
            If Not img.PropertyIdList.Contains(TagOrientation) Then Return
            Dim item = img.GetPropertyItem(TagOrientation)
            item.Value = BitConverter.GetBytes(CUShort(value))
            item.Len = item.Value.Length
            img.SetPropertyItem(item)
        Catch
            ' タグを直せなくても画像自体は使えるため無視する
        End Try
    End Sub

    ''' <summary>サムネイル関連タグか(引き継ぐとGDI+保存が壊れるため除外する)。</summary>
    Public Function IsThumbnailTag(id As Integer) As Boolean
        Return id = &H501B OrElse id = &H501C OrElse id = &H502D OrElse
               id = &H502E OrElse id = &H5090 OrElse id = &H5091
    End Function

    ''' <summary>GPS関連タグか(GDI+ではGPSタグはID 0-31に展開され、ポインタは0x8825)。</summary>
    Public Function IsGpsTag(id As Integer) As Boolean
        Return (id >= 0 AndAlso id <= 31) OrElse id = TagGpsIfdPointer
    End Function

    Public Function HasGpsTags(img As Image) As Boolean
        Try
            Return img.PropertyIdList.Any(Function(id) IsGpsTag(id))
        Catch
            Return False
        End Try
    End Function

    ''' <summary>
    ''' メタデータを方針に従って引き継ぐ。orientationApplied=True の場合、
    ''' 回転タグは1に直して二重回転を防ぐ。
    ''' </summary>
    Public Sub CopyPropertyItems(source As Image, target As Image,
                                 policy As MetadataPolicy,
                                 orientationApplied As Boolean)
        If policy = MetadataPolicy.StripAll Then Return
        Try
            For Each item In source.PropertyItems
                Try
                    If IsThumbnailTag(item.Id) Then Continue For
                    If policy = MetadataPolicy.KeepWithoutGps AndAlso IsGpsTag(item.Id) Then
                        Continue For
                    End If
                    If item.Value IsNot Nothing Then
                        item.Value = DirectCast(item.Value.Clone(), Byte())
                        item.Len = item.Value.Length
                    End If
                    If orientationApplied AndAlso item.Id = TagOrientation Then
                        item.Value = BitConverter.GetBytes(CUShort(1))
                        item.Len = item.Value.Length
                    End If
                    target.SetPropertyItem(item)
                Catch
                    ' 1項目の失敗で残りのメタデータ引き継ぎを止めない
                End Try
            Next
        Catch
            ' メタデータ引き継ぎ失敗で画像処理自体は止めない
        End Try
    End Sub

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

    ''' <summary>透過を指定背景色で潰した複製を返す(JPEG/BMP用)。</summary>
    Public Function FlattenAlpha(source As Bitmap, backgroundArgb As Integer) As Bitmap
        Dim flat As New Bitmap(source.Width, source.Height, PixelFormat.Format24bppRgb)
        Using g = Graphics.FromImage(flat)
            g.Clear(Color.FromArgb(backgroundArgb))
            g.DrawImage(source, 0, 0, source.Width, source.Height)
        End Using
        Return flat
    End Function

    ''' <summary>
    ''' Bitmap を保存する。format は解決済み(Png/Jpeg/Bmp)であること。
    ''' 既存ファイルは上書きしない(存在すれば IOException)。
    ''' JPEG/BMP は透過部分を指定背景色で埋め、JPEGは品質(1-100)を反映する。
    ''' PNG は透過を保持する。
    ''' </summary>
    Public Sub SaveBitmap(bmp As Bitmap, outputPath As String,
                          format As OutputImageFormat, jpegQuality As Integer,
                          Optional alphaBackgroundArgb As Integer = -1)
        If File.Exists(outputPath) Then
            Throw New IOException($"出力先に同名ファイルがあるため上書きしません: {Path.GetFileName(outputPath)}")
        End If
        Select Case format
            Case OutputImageFormat.Jpeg
                Using flat = FlattenAlpha(bmp, alphaBackgroundArgb)
                    CopyPropertyItems(bmp, flat, MetadataPolicy.KeepAll, False)
                    Dim codec = ImageCodecInfo.GetImageEncoders().
                        First(Function(c) c.FormatID = ImageFormat.Jpeg.Guid)
                    Using params As New EncoderParameters(1)
                        params.Param(0) = New EncoderParameter(
                            Encoder.Quality, CLng(Math.Max(1, Math.Min(100, jpegQuality))))
                        flat.Save(outputPath, codec, params)
                    End Using
                End Using
            Case OutputImageFormat.Bmp
                Using flat = FlattenAlpha(bmp, alphaBackgroundArgb)
                    flat.Save(outputPath, ImageFormat.Bmp)
                End Using
            Case OutputImageFormat.WebP, OutputImageFormat.Heic
                Throw New NotSupportedException(
                    $"{FormatHelper.DisplayName(format)}出力は有料版のみ対応しています。")
            Case Else
                bmp.Save(outputPath, ImageFormat.Png)
        End Select
    End Sub

    ''' <summary>
    ''' 予約済み出力パスへ原子的に保存する。同一フォルダの一時ファイルへ書いてから
    ''' 予約プレースホルダと置き換えるため、途中失敗で壊れた出力が残らない。
    ''' saveAction は一時パスへ実際に書く処理(有料版のWebP等も共通利用できる)。
    ''' </summary>
    Public Sub SaveToReservedPath(reservedPath As String, saveAction As Action(Of String))
        Dim folder = Path.GetDirectoryName(reservedPath)
        Dim tempPath = Path.Combine(folder,
            $".{Path.GetFileNameWithoutExtension(reservedPath)}.{Guid.NewGuid():N}.tmp{Path.GetExtension(reservedPath)}")
        Try
            saveAction(tempPath)
            File.Move(tempPath, reservedPath, True)
        Catch
            Try
                If File.Exists(tempPath) Then File.Delete(tempPath)
            Catch
            End Try
            Try
                ' 自分が予約した0バイトのプレースホルダだけ片付ける
                If File.Exists(reservedPath) AndAlso New FileInfo(reservedPath).Length = 0 Then
                    File.Delete(reservedPath)
                End If
            Catch
            End Try
            Throw
        End Try
    End Sub

    ''' <summary>同名ファイルがある場合は _1, _2 ... を付けて上書きを避ける(名前の提案のみ)。</summary>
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

    ''' <summary>
    ''' 出力パスを原子的に予約する(0バイトのプレースホルダを作成する)。
    ''' 並列処理でも同名が衝突しない。Skip方針で同名があれば Nothing、
    ''' Fail方針では IOException。RenameWithSuffix では連番で必ず予約する。
    ''' 予約したパスへは SaveToReservedPath で保存すること。
    ''' </summary>
    Public Function TryReserveOutputPath(folder As String, fileName As String,
                                         policy As CollisionPolicy) As String
        Directory.CreateDirectory(folder)
        Dim baseName = Path.GetFileNameWithoutExtension(fileName)
        Dim ext = Path.GetExtension(fileName)
        Dim i = 0
        Do
            Dim name = If(i = 0, fileName, $"{baseName}_{i}{ext}")
            Dim candidate = Path.Combine(folder, name)
            Try
                Using fs As New FileStream(candidate, FileMode.CreateNew,
                                           FileAccess.Write, FileShare.None)
                End Using
                Return candidate
            Catch ex As IOException When File.Exists(candidate)
                If policy = CollisionPolicy.Skip Then Return Nothing
                If policy = CollisionPolicy.Fail Then
                    Throw New IOException(
                        $"出力先に同名ファイルがあるため処理しません(上書き防止): {name}")
                End If
                i += 1
                If i > 9999 Then Throw New IOException("同名ファイルが多すぎて出力名を決められません。")
            End Try
        Loop
    End Function

    ''' <summary>予約プレースホルダを片付ける(自分が作った0バイトのものだけ)。</summary>
    Public Sub ReleaseReservation(reservedPath As String)
        Try
            If Not String.IsNullOrEmpty(reservedPath) AndAlso File.Exists(reservedPath) AndAlso
               New FileInfo(reservedPath).Length = 0 Then
                File.Delete(reservedPath)
            End If
        Catch
        End Try
    End Sub

    ''' <summary>ジャンクション/シンボリックリンクを解決した正規フォルダパス。</summary>
    Public Function CanonicalFolder(folder As String) As String
        If String.IsNullOrEmpty(folder) Then Return ""
        Dim full = Path.GetFullPath(folder).
            TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        Try
            Dim info As New DirectoryInfo(full)
            Dim guard = 0
            While info IsNot Nothing AndAlso info.LinkTarget IsNot Nothing AndAlso guard < 16
                Dim target = info.ResolveLinkTarget(True)
                If target Is Nothing Then Exit While
                full = target.FullName.TrimEnd(Path.DirectorySeparatorChar,
                                               Path.AltDirectorySeparatorChar)
                info = New DirectoryInfo(full)
                guard += 1
            End While
        Catch
            ' 解決できない場合はフルパスで判定する
        End Try
        Return full
    End Function

    ''' <summary>出力先が入力と同じフォルダかどうか(元画像保護の判定)。</summary>
    Public Function IsSameFolder(inputPath As String, outputFolder As String) As Boolean
        If String.IsNullOrEmpty(inputPath) OrElse String.IsNullOrEmpty(outputFolder) Then
            Return False
        End If
        Dim inputDir = CanonicalFolder(Path.GetDirectoryName(Path.GetFullPath(inputPath)))
        Dim outputDir = CanonicalFolder(outputFolder)
        Return String.Equals(inputDir, outputDir, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>2つのパスが同じファイルを指すか(リンク解決込み)。</summary>
    Public Function IsSameFile(pathA As String, pathB As String) As Boolean
        If String.IsNullOrEmpty(pathA) OrElse String.IsNullOrEmpty(pathB) Then Return False
        Dim a = Path.Combine(CanonicalFolder(Path.GetDirectoryName(Path.GetFullPath(pathA))),
                             Path.GetFileName(pathA))
        Dim b = Path.Combine(CanonicalFolder(Path.GetDirectoryName(Path.GetFullPath(pathB))),
                             Path.GetFileName(pathB))
        Return String.Equals(a, b, StringComparison.OrdinalIgnoreCase)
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
            If FormatHelper.IsProOnlyInput(inputPath) Then
                result.Message = "WebP/HEIC入力は有料版のみ対応のためスキップしました。"
            Else
                result.Message = $"対応外の形式のためスキップしました(対応入力: {FormatHelper.SupportedInputText})。"
            End If
            Return result
        End If
        If options.Format = OutputImageFormat.WebP OrElse
           options.Format = OutputImageFormat.Heic Then
            result.Status = ProcessStatus.Skipped
            result.Message = $"{FormatHelper.DisplayName(options.Format)}出力は有料版のみ対応のためスキップしました。"
            Return result
        End If
        If IsSameFolder(inputPath, options.OutputFolder) Then
            result.Status = ProcessStatus.Skipped
            result.Message = "元画像と同じフォルダへの出力は、元画像保護のためスキップしました。別の出力先を指定してください。"
            Return result
        End If

        Dim reservedPath As String = Nothing
        Try
            Directory.CreateDirectory(options.OutputFolder)
            Using source = LoadBitmap(inputPath, options.ApplyExifOrientation)
                result.InputWidth = source.Width
                result.InputHeight = source.Height
                Dim size = ComputeResizedSize(source.Width, source.Height,
                                              options.TargetWidth, options.AllowUpscale)
                Using resized = ResizeBitmap(source, size)
                    If postProcess IsNot Nothing Then postProcess(resized)
                    CopyPropertyItems(source, resized, options.Metadata,
                                      options.ApplyExifOrientation)
                    Dim resolved = FormatHelper.ResolveFormat(options.Format, inputPath)
                    Dim name = If(String.IsNullOrWhiteSpace(outputFileName),
                                  Path.GetFileNameWithoutExtension(inputPath),
                                  Path.GetFileNameWithoutExtension(outputFileName)) &
                               FormatHelper.ExtensionFor(resolved)
                    reservedPath = TryReserveOutputPath(options.OutputFolder, name,
                                                        options.Collision)
                    If reservedPath Is Nothing Then
                        result.Status = ProcessStatus.Skipped
                        result.Message = $"出力先に同名ファイルがあるためスキップしました(上書き防止): {name}"
                        Return result
                    End If
                    If IsSameFile(inputPath, reservedPath) Then
                        ReleaseReservation(reservedPath)
                        reservedPath = Nothing
                        result.Status = ProcessStatus.Skipped
                        result.Message = "出力先が元画像そのものになるためスキップしました(上書き防止)。"
                        Return result
                    End If
                    Dim renamed = Not String.Equals(Path.GetFileName(reservedPath), name,
                                                    StringComparison.OrdinalIgnoreCase)
                    SaveToReservedPath(reservedPath,
                        Sub(tempPath) SaveBitmap(resized, tempPath, resolved,
                                                 options.JpegQuality,
                                                 options.AlphaBackgroundArgb))
                    result.OutputPath = reservedPath
                    reservedPath = Nothing
                    result.OutputWidth = resized.Width
                    result.OutputHeight = resized.Height
                    result.Status = ProcessStatus.Success
                    result.Message = $"{source.Width}x{source.Height} -> {resized.Width}x{resized.Height} ({FormatHelper.DisplayName(resolved)})"
                    If renamed Then result.Message &= " / 同名回避のため連番を付けました"
                    If options.Metadata = MetadataPolicy.StripAll Then
                        result.Message &= " / メタデータ削除済み(GPS含む)"
                    ElseIf options.Metadata = MetadataPolicy.KeepWithoutGps Then
                        result.Message &= " / GPS削除済み"
                    End If
                End Using
            End Using
        Catch ex As Exception
            ReleaseReservation(reservedPath)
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
