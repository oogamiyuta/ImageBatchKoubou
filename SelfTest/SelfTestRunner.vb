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
              Not FormatHelper.IsSupportedInput("d.txt"))
    End Sub

    Private Sub TestEditionGates()
        Check("edition-free", EditionGate.Current = Edition.Free AndAlso
              Not EditionGate.IsPro)
        Check("edition-pro-features-off",
              Not EditionGate.CanWatermark AndAlso Not EditionGate.CanPreset AndAlso
              Not EditionGate.CanNamingPattern AndAlso Not EditionGate.CanMultiSize AndAlso
              Not EditionGate.CanRecursive)
    End Sub

End Module
