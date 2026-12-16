Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Text

''' <summary>
''' 自動検証(無料版)。サンプル画像を生成し、出力寸法・形式・ファイル存在、
''' リサイズ比率、形式変換、JPEG品質、元画像不変、異常入力を機械検証する。
''' </summary>
Public Module SelfTestRunner

    Private _passed As Integer
    Private _failed As Integer
    Private ReadOnly _log As New StringBuilder()

    Public Function Run(outputDir As String) As Integer
        _passed = 0
        _failed = 0
        _log.Clear()
        Dim inputDir = Path.Combine(outputDir, "input")
        Dim outDir = Path.Combine(outputDir, "output")
        Directory.CreateDirectory(inputDir)
        Directory.CreateDirectory(outDir)

        TestComputeSize()
        TestProcess(inputDir, outDir)
        TestInvalid(inputDir, outDir)
        TestCollision(inputDir, outDir)
        TestExifAndAlpha(inputDir, outDir)
        TestEditionGates()

        Dim summary = $"selftest: {_passed} passed, {_failed} failed"
        _log.AppendLine(summary)
        Console.WriteLine(_log.ToString())
        File.WriteAllText(Path.Combine(outputDir, "selftest-report.txt"),
                          _log.ToString(), New UTF8Encoding(False))
        Return If(_failed = 0, 0, 1)
    End Function

    Private Sub Check(name As String, condition As Boolean, Optional detail As String = "")
        If condition Then
            _passed += 1
            _log.AppendLine($"PASS {name}")
        Else
            _failed += 1
            _log.AppendLine($"FAIL {name} {detail}")
        End If
    End Sub

    ''' <summary>グラデーションのサンプル画像を作る。</summary>
    Private Function MakeSample(filePath As String, width As Integer, height As Integer,
                                format As ImageFormat, Optional alpha As Boolean = False) As String
        Using bmp As New Bitmap(width, height, PixelFormat.Format32bppArgb)
            For y = 0 To height - 1
                For x = 0 To width - 1
                    Dim r = CInt(255 * x / Math.Max(1, width - 1))
                    Dim g = CInt(255 * y / Math.Max(1, height - 1))
                    Dim a = If(alpha, 0, 255)
                    bmp.SetPixel(x, y, Color.FromArgb(a, r, g, 128))
                Next
            Next
            bmp.Save(filePath, format)
        End Using
        Return filePath
    End Function

    Private Function MakeNoise(filePath As String, width As Integer, height As Integer) As String
        Dim rnd As New Random(42)
        Using bmp As New Bitmap(width, height, PixelFormat.Format24bppRgb)
            For y = 0 To height - 1
                For x = 0 To width - 1
                    bmp.SetPixel(x, y, Color.FromArgb(rnd.Next(256), rnd.Next(256), rnd.Next(256)))
                Next
            Next
            bmp.Save(filePath, ImageFormat.Png)
        End Using
        Return filePath
    End Function

    Private Function Options(outDir As String, width As Integer, format As OutputImageFormat,
                             Optional quality As Integer = 85,
                             Optional upscale As Boolean = True) As BatchOptions
        Return New BatchOptions With {
            .TargetWidth = width, .AllowUpscale = upscale, .Format = format,
            .JpegQuality = quality, .OutputFolder = outDir}
    End Function

    Private Function RawFormatOf(filePath As String) As Guid
        If String.IsNullOrEmpty(filePath) OrElse Not File.Exists(filePath) Then
            Return Guid.Empty
        End If
        Using fs As New FileStream(filePath, FileMode.Open, FileAccess.Read)
            Using img = Image.FromStream(fs)
                Return img.RawFormat.Guid
            End Using
        End Using
    End Function

    ' ---------- 寸法計算 ----------

    Private Sub TestComputeSize()
        Dim s1 = ImageProcessor.ComputeResizedSize(400, 200, 200, True)
        Check("resize-half", s1.Width = 200 AndAlso s1.Height = 100, s1.ToString())
        Dim s2 = ImageProcessor.ComputeResizedSize(400, 200, 0, True)
        Check("resize-none", s2.Width = 400 AndAlso s2.Height = 200, s2.ToString())
        Dim s3 = ImageProcessor.ComputeResizedSize(400, 200, 800, False)
        Check("resize-no-upscale", s3.Width = 400 AndAlso s3.Height = 200, s3.ToString())
        Dim s4 = ImageProcessor.ComputeResizedSize(400, 200, 800, True)
        Check("resize-upscale", s4.Width = 800 AndAlso s4.Height = 400, s4.ToString())
        Dim s5 = ImageProcessor.ComputeResizedSize(333, 111, 100, True)
        Check("resize-rounding", s5.Width = 100 AndAlso s5.Height = 33, s5.ToString())
        Dim s6 = ImageProcessor.ComputeResizedSize(1000, 2, 10, True)
        Check("resize-min-height", s6.Width = 10 AndAlso s6.Height = 1, s6.ToString())
    End Sub

    ' ---------- 実処理 ----------

    Private Sub TestProcess(inputDir As String, outDir As String)
        Dim png = MakeSample(Path.Combine(inputDir, "sample-a.png"), 400, 200, ImageFormat.Png)
        Dim jpg = MakeSample(Path.Combine(inputDir, "sample-b.jpg"), 300, 300, ImageFormat.Jpeg)
        Dim bmp = MakeSample(Path.Combine(inputDir, "sample-c.bmp"), 120, 80, ImageFormat.Bmp)
        Dim gif = MakeSample(Path.Combine(inputDir, "sample-d.gif"), 64, 64, ImageFormat.Gif)
        Dim originalBytes = File.ReadAllBytes(png)

        ' リサイズ+PNG出力
        Dim r1 = ImageProcessor.ProcessOne(png, Options(outDir, 200, OutputImageFormat.Png))
        Check("process-png-success", r1.Status = ProcessStatus.Success, r1.Message)
        Check("process-png-exists", File.Exists(r1.OutputPath))
        Check("process-png-size", r1.OutputWidth = 200 AndAlso r1.OutputHeight = 100)
        Check("process-png-format", RawFormatOf(r1.OutputPath) = ImageFormat.Png.Guid)
        Check("original-unchanged",
              File.ReadAllBytes(png).SequenceEqual(originalBytes))

        ' PNG -> JPEG変換
        Dim r2 = ImageProcessor.ProcessOne(png, Options(outDir, 0, OutputImageFormat.Jpeg))
        Check("convert-jpeg-success", r2.Status = ProcessStatus.Success, r2.Message)
        Check("convert-jpeg-ext", Path.GetExtension(r2.OutputPath) = ".jpg")
        Check("convert-jpeg-format", RawFormatOf(r2.OutputPath) = ImageFormat.Jpeg.Guid)
        Check("convert-jpeg-size-kept", r2.OutputWidth = 400 AndAlso r2.OutputHeight = 200)

        ' JPEG -> BMP変換
        Dim r3 = ImageProcessor.ProcessOne(jpg, Options(outDir, 150, OutputImageFormat.Bmp))
        Check("convert-bmp-success", r3.Status = ProcessStatus.Success, r3.Message)
        Check("convert-bmp-format", RawFormatOf(r3.OutputPath) = ImageFormat.Bmp.Guid)
        Check("convert-bmp-size", r3.OutputWidth = 150 AndAlso r3.OutputHeight = 150)

        ' 元の形式: BMPはBMP、GIFはPNG
        Dim r4 = ImageProcessor.ProcessOne(bmp, Options(outDir, 60, OutputImageFormat.KeepOriginal))
        Check("keep-bmp", r4.Status = ProcessStatus.Success AndAlso
              Path.GetExtension(r4.OutputPath) = ".bmp", r4.Message)
        Dim r5 = ImageProcessor.ProcessOne(gif, Options(outDir, 32, OutputImageFormat.KeepOriginal))
        Check("keep-gif-to-png", r5.Status = ProcessStatus.Success AndAlso
              Path.GetExtension(r5.OutputPath) = ".png", r5.Message)

        ' JPEG品質: ノイズ画像では低品質の方が小さい
        Dim noise = MakeNoise(Path.Combine(inputDir, "noise.png"), 200, 200)
        Dim lowDir = Path.Combine(outDir, "q10")
        Dim highDir = Path.Combine(outDir, "q95")
        Dim rLow = ImageProcessor.ProcessOne(noise, Options(lowDir, 0, OutputImageFormat.Jpeg, 10))
        Dim rHigh = ImageProcessor.ProcessOne(noise, Options(highDir, 0, OutputImageFormat.Jpeg, 95))
        Check("jpeg-quality-effect",
              rLow.Status = ProcessStatus.Success AndAlso
              rHigh.Status = ProcessStatus.Success AndAlso
              New FileInfo(rLow.OutputPath).Length < New FileInfo(rHigh.OutputPath).Length,
              $"{rLow.Message} / {rHigh.Message}")

        ' 透過PNG -> JPEG は白背景になる
        Dim alphaPng = MakeSample(Path.Combine(inputDir, "alpha.png"), 50, 50,
                                  ImageFormat.Png, alpha:=True)
        Dim r6 = ImageProcessor.ProcessOne(alphaPng, Options(outDir, 0, OutputImageFormat.Jpeg))
        Dim cornerOk = False
        If r6.Status = ProcessStatus.Success Then
            Using outBmp = ImageProcessor.LoadBitmap(r6.OutputPath)
                Dim c = outBmp.GetPixel(2, 2)
                cornerOk = c.R > 240 AndAlso c.G > 240 AndAlso c.B > 240
            End Using
        End If
        Check("jpeg-alpha-flatten-white", cornerOk, r6.Message)

        ' 同名出力は連番で上書き回避
        Dim r7a = ImageProcessor.ProcessOne(png, Options(outDir, 100, OutputImageFormat.Png))
        Dim r7b = ImageProcessor.ProcessOne(png, Options(outDir, 100, OutputImageFormat.Png))
        Check("unique-output-name",
              r7a.Status = ProcessStatus.Success AndAlso
              r7b.Status = ProcessStatus.Success AndAlso
              r7a.OutputPath <> r7b.OutputPath AndAlso File.Exists(r7a.OutputPath))

        ' 一括処理
        Dim many = ImageProcessor.ProcessMany({png, jpg, bmp},
                                              Options(Path.Combine(outDir, "many"),
                                                      100, OutputImageFormat.Png))
        Check("process-many", many.Count = 3 AndAlso
              many.All(Function(r) r.Status = ProcessStatus.Success))
    End Sub

    ' ---------- 異常入力 ----------

    Private Sub TestInvalid(inputDir As String, outDir As String)
        Dim png = Path.Combine(inputDir, "sample-a.png")

        Dim txt = Path.Combine(inputDir, "note.txt")
        File.WriteAllText(txt, "not an image", New UTF8Encoding(False))
        Dim rTxt = ImageProcessor.ProcessOne(txt, Options(outDir, 100, OutputImageFormat.Png))
        Check("unsupported-skipped", rTxt.Status = ProcessStatus.Skipped AndAlso
              rTxt.Message.Contains("対応外"), rTxt.Message)

        Dim corrupt = Path.Combine(inputDir, "corrupt.png")
        File.WriteAllText(corrupt, "this is not png data", New UTF8Encoding(False))
        Dim rCorrupt = ImageProcessor.ProcessOne(corrupt, Options(outDir, 100, OutputImageFormat.Png))
        Check("corrupt-failed", rCorrupt.Status = ProcessStatus.Failed, rCorrupt.Message)

        Dim rMissing = ImageProcessor.ProcessOne(Path.Combine(inputDir, "missing.png"),
                                                 Options(outDir, 100, OutputImageFormat.Png))
        Check("missing-failed", rMissing.Status = ProcessStatus.Failed, rMissing.Message)

        Dim rSame = ImageProcessor.ProcessOne(png, Options(inputDir, 100, OutputImageFormat.Png))
        Check("same-folder-skipped", rSame.Status = ProcessStatus.Skipped AndAlso
              rSame.Message.Contains("元画像"), rSame.Message)

        Dim rQuality = ImageProcessor.ProcessOne(png, Options(outDir, 100, OutputImageFormat.Jpeg, 0))
        Check("quality-zero-failed", rQuality.Status = ProcessStatus.Failed, rQuality.Message)
        Dim rQuality2 = ImageProcessor.ProcessOne(png, Options(outDir, 100, OutputImageFormat.Jpeg, 101))
        Check("quality-101-failed", rQuality2.Status = ProcessStatus.Failed, rQuality2.Message)

        Dim rWidth = ImageProcessor.ProcessOne(png, Options(outDir, -10, OutputImageFormat.Png))
        Check("negative-width-failed", rWidth.Status = ProcessStatus.Failed, rWidth.Message)

        Dim rNoOut = ImageProcessor.ProcessOne(png, Options("", 100, OutputImageFormat.Png))
        Check("no-output-folder-failed", rNoOut.Status = ProcessStatus.Failed, rNoOut.Message)

        Check("supported-check",
              FormatHelper.IsSupportedInput("a.PNG") AndAlso
              FormatHelper.IsSupportedInput("b.jpeg") AndAlso
              Not FormatHelper.IsSupportedInput("c.webp") AndAlso
              FormatHelper.IsProOnlyInput("c.webp") AndAlso
              FormatHelper.IsProOnlyInput("e.heic") AndAlso
              Not FormatHelper.IsSupportedInput("d.txt"))
    End Sub

    Private Sub TestEditionGates()
        Check("edition-free", EditionGate.Current = Edition.Free AndAlso
              Not EditionGate.IsPro)
        Check("edition-pro-features-off",
              Not EditionGate.CanWatermark AndAlso Not EditionGate.CanPreset AndAlso
              Not EditionGate.CanNamingPattern AndAlso Not EditionGate.CanMultiSize AndAlso
              Not EditionGate.CanRecursive AndAlso Not EditionGate.CanParallelBatch AndAlso
              Not EditionGate.CanWebpHeic AndAlso Not EditionGate.CanPresetShare)
    End Sub

    ' ---------- 上書き防止・同名回避 ----------

    Private Sub TestCollision(inputDir As String, outDir As String)
        Dim runId = Guid.NewGuid().ToString("N").Substring(0, 8)
        Dim srcDir = Path.Combine(inputDir, "collision-src-" & runId)
        Dim dstDir = Path.Combine(outDir, "collision-" & runId)
        Directory.CreateDirectory(srcDir)
        Directory.CreateDirectory(dstDir)
        Dim src = MakeSample(Path.Combine(srcDir, "photo.png"), 60, 30, ImageFormat.Png)
        Dim sentinel = Path.Combine(dstDir, "photo.png")
        File.WriteAllText(sentinel, "sentinel-do-not-overwrite", New UTF8Encoding(False))

        Dim o1 = Options(dstDir, 30, OutputImageFormat.Png)
        Dim r1 = ImageProcessor.ProcessOne(src, o1)
        Check("collision-rename-success", r1.Status = ProcessStatus.Success AndAlso
              Path.GetFileName(r1.OutputPath) = "photo_1.png", r1.Message)
        Check("collision-sentinel-unchanged",
              File.ReadAllText(sentinel) = "sentinel-do-not-overwrite")

        Dim o2 = Options(dstDir, 30, OutputImageFormat.Png)
        o2.Collision = CollisionPolicy.Skip
        Dim r2 = ImageProcessor.ProcessOne(src, o2)
        Check("collision-skip", r2.Status = ProcessStatus.Skipped AndAlso
              r2.Message.Contains("上書き防止"), r2.Message)
        Check("collision-skip-sentinel-unchanged",
              File.ReadAllText(sentinel) = "sentinel-do-not-overwrite")

        Dim o3 = Options(dstDir, 30, OutputImageFormat.Png)
        o3.Collision = CollisionPolicy.Fail
        Dim r3 = ImageProcessor.ProcessOne(src, o3)
        Check("collision-fail", r3.Status = ProcessStatus.Failed AndAlso
              r3.Message.Contains("上書き防止"), r3.Message)

        Dim srcDir2 = Path.Combine(inputDir, "collision-src2")
        Directory.CreateDirectory(srcDir2)
        Dim src2 = MakeSample(Path.Combine(srcDir2, "photo.png"), 40, 40, ImageFormat.Png)
        Dim manyDir = Path.Combine(outDir, "collision-many")
        Dim many = ImageProcessor.ProcessMany({src, src2},
                                              Options(manyDir, 20, OutputImageFormat.Png))
        Check("collision-batch-same-name",
              many.All(Function(r) r.Status = ProcessStatus.Success) AndAlso
              many(0).OutputPath <> many(1).OutputPath AndAlso
              many.All(Function(r) File.Exists(r.OutputPath)),
              String.Join(" / ", many.Select(Function(r) r.Message)))

        Dim tricky = Path.Combine(outDir, "..", "input", "collision-src-" & runId)
        Dim rTricky = ImageProcessor.ProcessOne(src, Options(tricky, 30, OutputImageFormat.Png))
        Check("collision-same-folder-relative",
              rTricky.Status = ProcessStatus.Skipped, rTricky.Message)

        Dim threw = False
        Try
            Using bmp As New Bitmap(10, 10)
                ImageProcessor.SaveBitmap(bmp, sentinel, OutputImageFormat.Png, 85)
            End Using
        Catch ex As IOException
            threw = True
        End Try
        Check("savebitmap-refuses-overwrite", threw AndAlso
              File.ReadAllText(sentinel) = "sentinel-do-not-overwrite")

        Dim resDir = Path.Combine(outDir, "reserve")
        Dim p1 = ImageProcessor.TryReserveOutputPath(resDir, "a.png",
                                                     CollisionPolicy.RenameWithSuffix)
        Dim p2 = ImageProcessor.TryReserveOutputPath(resDir, "a.png",
                                                     CollisionPolicy.RenameWithSuffix)
        Check("reserve-unique", p1 <> p2 AndAlso File.Exists(p1) AndAlso File.Exists(p2))
        Check("reserve-skip-nothing",
              ImageProcessor.TryReserveOutputPath(resDir, "a.png",
                                                  CollisionPolicy.Skip) Is Nothing)
        ImageProcessor.ReleaseReservation(p1)
        ImageProcessor.ReleaseReservation(p2)
    End Sub

    ' ---------- EXIF回転・GPS・透過 ----------

    Private Function MakePropertyItem(id As Integer, type As Short,
                                      value As Byte()) As PropertyItem
        Dim item = DirectCast(
            System.Runtime.CompilerServices.RuntimeHelpers.
                GetUninitializedObject(GetType(PropertyItem)), PropertyItem)
        item.Id = id
        item.Type = type
        item.Value = value
        item.Len = value.Length
        Return item
    End Function

    ''' <summary>EXIF回転6・GPS・説明文を持つJPEGを作る(架空の座標)。</summary>
    Private Function MakeExifJpeg(filePath As String) As String
        Using bmp As New Bitmap(80, 40, PixelFormat.Format24bppRgb)
            Using g = Graphics.FromImage(bmp)
                g.Clear(Color.FromArgb(255, 30, 60, 200))
                Using brush As New SolidBrush(Color.FromArgb(255, 230, 30, 30))
                    g.FillRectangle(brush, 0, 0, 20, 40)
                End Using
            End Using
            bmp.SetPropertyItem(MakePropertyItem(ImageProcessor.TagOrientation, 3,
                                                 BitConverter.GetBytes(CUShort(6))))
            Dim desc = Encoding.ASCII.GetBytes("sample-description" & ChrW(0))
            bmp.SetPropertyItem(MakePropertyItem(&H10E, 2, desc))
            bmp.SetPropertyItem(MakePropertyItem(1, 2, Encoding.ASCII.GetBytes("N" & ChrW(0))))
            Dim rationals As New List(Of Byte)()
            For Each pair In {(35, 1), (41, 1), (0, 1)}
                rationals.AddRange(BitConverter.GetBytes(pair.Item1))
                rationals.AddRange(BitConverter.GetBytes(pair.Item2))
            Next
            bmp.SetPropertyItem(MakePropertyItem(2, 5, rationals.ToArray()))
            bmp.Save(filePath, ImageFormat.Jpeg)
        End Using
        Return filePath
    End Function

    Private Sub TestExifAndAlpha(inputDir As String, outDir As String)
        Dim exifDir = Path.Combine(inputDir, "exif-src")
        Directory.CreateDirectory(exifDir)
        Dim src = MakeExifJpeg(Path.Combine(exifDir, "rotated.jpg"))

        Using raw = ImageProcessor.LoadBitmap(src, applyExifOrientation:=False)
            Check("exif-fixture-orientation", ImageProcessor.GetOrientation(raw) = 6)
            Check("exif-fixture-gps", ImageProcessor.HasGpsTags(raw))
            Check("exif-fixture-size", raw.Width = 80 AndAlso raw.Height = 40)
        End Using

        Dim o1 = Options(Path.Combine(outDir, "exif-default"), 0, OutputImageFormat.Jpeg)
        Dim r1 = ImageProcessor.ProcessOne(src, o1)
        Check("exif-default-success", r1.Status = ProcessStatus.Success, r1.Message)
        Check("exif-orientation-applied-size",
              r1.OutputWidth = 40 AndAlso r1.OutputHeight = 80,
              $"{r1.OutputWidth}x{r1.OutputHeight}")
        Using outBmp = ImageProcessor.LoadBitmap(r1.OutputPath, applyExifOrientation:=False)
            Check("exif-default-no-gps", Not ImageProcessor.HasGpsTags(outBmp))
            Check("exif-default-no-description",
                  Not outBmp.PropertyIdList.Contains(&H10E))
            Check("exif-default-orientation-reset",
                  ImageProcessor.GetOrientation(outBmp) = 1)
            Dim top = outBmp.GetPixel(20, 4)
            Dim bottom = outBmp.GetPixel(20, 75)
            Check("exif-orientation-pixel", top.R > 150 AndAlso bottom.B > 120,
                  $"top={top} bottom={bottom}")
        End Using

        Dim o2 = Options(Path.Combine(outDir, "exif-keep-nogps"), 0, OutputImageFormat.Jpeg)
        o2.Metadata = MetadataPolicy.KeepWithoutGps
        Dim r2 = ImageProcessor.ProcessOne(src, o2)
        Using outBmp = ImageProcessor.LoadBitmap(r2.OutputPath, applyExifOrientation:=False)
            Check("exif-keep-nogps-no-gps", Not ImageProcessor.HasGpsTags(outBmp))
            Check("exif-keep-nogps-description-kept",
                  outBmp.PropertyIdList.Contains(&H10E))
        End Using

        Dim o3 = Options(Path.Combine(outDir, "exif-keep-all"), 0, OutputImageFormat.Jpeg)
        o3.Metadata = MetadataPolicy.KeepAll
        Dim r3 = ImageProcessor.ProcessOne(src, o3)
        Using outBmp = ImageProcessor.LoadBitmap(r3.OutputPath, applyExifOrientation:=False)
            Check("exif-keep-all-gps-kept", ImageProcessor.HasGpsTags(outBmp))
        End Using

        Dim o4 = Options(Path.Combine(outDir, "exif-no-rotate"), 0, OutputImageFormat.Jpeg)
        o4.ApplyExifOrientation = False
        Dim r4 = ImageProcessor.ProcessOne(src, o4)
        Check("exif-no-rotate-size", r4.OutputWidth = 80 AndAlso r4.OutputHeight = 40,
              $"{r4.OutputWidth}x{r4.OutputHeight}")

        Dim alphaPng = Path.Combine(inputDir, "alpha.png")
        Dim oPng = Options(Path.Combine(outDir, "alpha-png"), 0, OutputImageFormat.Png)
        Dim rPng = ImageProcessor.ProcessOne(alphaPng, oPng)
        Using outBmp = ImageProcessor.LoadBitmap(rPng.OutputPath)
            Check("alpha-png-preserved", outBmp.GetPixel(2, 2).A = 0,
                  outBmp.GetPixel(2, 2).ToString())
        End Using
        Dim oJpeg = Options(Path.Combine(outDir, "alpha-black"), 0, OutputImageFormat.Jpeg)
        oJpeg.AlphaBackgroundArgb = Color.Black.ToArgb()
        Dim rJpeg = ImageProcessor.ProcessOne(alphaPng, oJpeg)
        Using outBmp = ImageProcessor.LoadBitmap(rJpeg.OutputPath)
            Dim c = outBmp.GetPixel(2, 2)
            Check("alpha-jpeg-black-background", c.R < 20 AndAlso c.G < 20 AndAlso c.B < 20,
                  c.ToString())
        End Using
        Dim oBmp = Options(Path.Combine(outDir, "alpha-bmp"), 0, OutputImageFormat.Bmp)
        oBmp.AlphaBackgroundArgb = Color.Black.ToArgb()
        Dim rBmp = ImageProcessor.ProcessOne(alphaPng, oBmp)
        Using outBmp = ImageProcessor.LoadBitmap(rBmp.OutputPath)
            Dim c = outBmp.GetPixel(2, 2)
            Check("alpha-bmp-black-background", c.R < 20 AndAlso c.G < 20 AndAlso c.B < 20,
                  c.ToString())
        End Using
    End Sub

End Module
