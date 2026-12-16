Imports System.IO
Imports System.Threading.Tasks
Imports System.Windows.Forms

''' <summary>
''' メイン画面(無料版)。有料版はこのフォームを継承し、ExtraPanel へ
''' 追加コントロールを載せて RunBatch を差し替える。
''' </summary>
Public Class MainForm
    Inherits Form

    Protected ReadOnly LstFiles As New ListBox()
    Protected ReadOnly LstResults As New ListView()
    Protected ReadOnly NumWidth As New NumericUpDown()
    Protected ReadOnly ChkUpscale As New CheckBox()
    Protected ReadOnly CmbFormat As New ComboBox()
    Protected ReadOnly NumQuality As New NumericUpDown()
    Protected ReadOnly TxtOutput As New TextBox()
    Protected ReadOnly CmbCollision As New ComboBox()
    Protected ReadOnly CmbMetadata As New ComboBox()
    Protected ReadOnly CmbAlphaBackground As New ComboBox()
    Protected ReadOnly ChkExifOrientation As New CheckBox()
    Protected ReadOnly BtnRun As New Button()
    Protected ReadOnly LblStatus As New Label()
    Protected ReadOnly ExtraPanel As New FlowLayoutPanel()

    Private ReadOnly _btnAddFiles As New Button()
    Private ReadOnly _btnAddFolder As New Button()
    Private ReadOnly _btnRemove As New Button()
    Private ReadOnly _btnClear As New Button()
    Private ReadOnly _btnBrowseOutput As New Button()

    Public Sub New()
        Text = $"画像一括工房 ({EditionGate.DisplayName})"
        Width = 920
        Height = 680
        MinimumSize = New Drawing.Size(760, 560)
        StartPosition = FormStartPosition.CenterScreen
        AllowDrop = True
        BuildLayout()
        AddHandler DragEnter, AddressOf HandleDragEnter
        AddHandler DragDrop, AddressOf HandleDragDrop
    End Sub

    Private Sub BuildLayout()
        Dim root As New TableLayoutPanel With {
            .Dock = DockStyle.Fill, .ColumnCount = 1, .RowCount = 5,
            .Padding = New Padding(10)}
        root.RowStyles.Add(New RowStyle(SizeType.Percent, 38))
        root.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        root.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        root.RowStyles.Add(New RowStyle(SizeType.AutoSize))
        root.RowStyles.Add(New RowStyle(SizeType.Percent, 62))

        ' --- ファイル一覧 ---
        Dim filePanel As New TableLayoutPanel With {
            .Dock = DockStyle.Fill, .ColumnCount = 2, .RowCount = 1}
        filePanel.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        filePanel.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        LstFiles.Dock = DockStyle.Fill
        LstFiles.SelectionMode = SelectionMode.MultiExtended
        LstFiles.AllowDrop = True
        AddHandler LstFiles.DragEnter, AddressOf HandleDragEnter
        AddHandler LstFiles.DragDrop, AddressOf HandleDragDrop
        filePanel.Controls.Add(LstFiles, 0, 0)
        Dim fileButtons As New FlowLayoutPanel With {
            .FlowDirection = FlowDirection.TopDown, .AutoSize = True,
            .WrapContents = False}
        _btnAddFiles.Text = "ファイルを追加"
        _btnAddFolder.Text = "フォルダを追加"
        _btnRemove.Text = "選択を除去"
        _btnClear.Text = "すべて消去"
        For Each b In {_btnAddFiles, _btnAddFolder, _btnRemove, _btnClear}
            b.Width = 140
            fileButtons.Controls.Add(b)
        Next
        filePanel.Controls.Add(fileButtons, 1, 0)
        root.Controls.Add(filePanel, 0, 0)
        AddHandler _btnAddFiles.Click, AddressOf OnAddFiles
        AddHandler _btnAddFolder.Click, AddressOf OnAddFolder
        AddHandler _btnRemove.Click, AddressOf OnRemoveSelected
        AddHandler _btnClear.Click, Sub() LstFiles.Items.Clear()

        ' --- 基本設定 ---
        Dim optionsPanel As New FlowLayoutPanel With {
            .Dock = DockStyle.Fill, .AutoSize = True, .WrapContents = True}
        optionsPanel.Controls.Add(MakeLabel("出力幅(px、0=変更なし):"))
        NumWidth.Minimum = 0
        NumWidth.Maximum = 20000
        NumWidth.Value = 1200
        NumWidth.Width = 90
        optionsPanel.Controls.Add(NumWidth)
        ChkUpscale.Text = "拡大もする"
        ChkUpscale.AutoSize = True
        optionsPanel.Controls.Add(ChkUpscale)
        optionsPanel.Controls.Add(MakeLabel("出力形式:"))
        CmbFormat.DropDownStyle = ComboBoxStyle.DropDownList
        CmbFormat.Width = 190
        For Each f In AvailableFormats()
            CmbFormat.Items.Add(FormatHelper.DisplayName(f))
        Next
        CmbFormat.SelectedIndex = 0
        optionsPanel.Controls.Add(CmbFormat)
        optionsPanel.Controls.Add(MakeLabel("JPEG品質(1-100):"))
        NumQuality.Minimum = 1
        NumQuality.Maximum = 100
        NumQuality.Value = 85
        NumQuality.Width = 70
        optionsPanel.Controls.Add(NumQuality)
        ' --- 上書き防止・EXIF・透過背景 ---
        optionsPanel.Controls.Add(MakeLabel("同名ファイル:"))
        CmbCollision.DropDownStyle = ComboBoxStyle.DropDownList
        CmbCollision.Width = 190
        For Each c In {CollisionPolicy.RenameWithSuffix, CollisionPolicy.Skip,
                       CollisionPolicy.Fail}
            CmbCollision.Items.Add(FormatHelper.CollisionDisplayName(c))
        Next
        CmbCollision.SelectedIndex = 0
        optionsPanel.Controls.Add(CmbCollision)
        ChkExifOrientation.Text = "EXIF回転を反映"
        ChkExifOrientation.AutoSize = True
        ChkExifOrientation.Checked = True
        optionsPanel.Controls.Add(ChkExifOrientation)
        optionsPanel.Controls.Add(MakeLabel("メタデータ:"))
        CmbMetadata.DropDownStyle = ComboBoxStyle.DropDownList
        CmbMetadata.Width = 210
        For Each m In {MetadataPolicy.StripAll, MetadataPolicy.KeepWithoutGps,
                       MetadataPolicy.KeepAll}
            CmbMetadata.Items.Add(FormatHelper.MetadataDisplayName(m))
        Next
        CmbMetadata.SelectedIndex = 0
        optionsPanel.Controls.Add(CmbMetadata)
        optionsPanel.Controls.Add(MakeLabel("透過の背景(JPEG/BMP):"))
        CmbAlphaBackground.DropDownStyle = ComboBoxStyle.DropDownList
        CmbAlphaBackground.Width = 90
        CmbAlphaBackground.Items.AddRange({"白", "黒", "グレー"})
        CmbAlphaBackground.SelectedIndex = 0
        optionsPanel.Controls.Add(CmbAlphaBackground)
        root.Controls.Add(optionsPanel, 0, 1)

        ' --- 追加設定(有料版が使う。無料版は案内のみ) ---
        ExtraPanel.Dock = DockStyle.Fill
        ExtraPanel.AutoSize = True
        ExtraPanel.WrapContents = True
        If Not EditionGate.IsPro Then
            Dim proLabel As New Label With {
                .AutoSize = True,
                .Text = "有料版では透かし文字入れ、プリセット保存、命名パターン、" &
                        "BOOTH商品画像(1200x1200)などの複数サイズ一括出力、" &
                        "サブフォルダ再帰が使えます。"}
            ExtraPanel.Controls.Add(proLabel)
        End If
        root.Controls.Add(ExtraPanel, 0, 2)

        ' --- 出力先と実行 ---
        Dim runPanel As New TableLayoutPanel With {
            .Dock = DockStyle.Fill, .ColumnCount = 4, .RowCount = 1}
        runPanel.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        runPanel.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        runPanel.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        runPanel.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        runPanel.Controls.Add(MakeLabel("出力先フォルダ:"), 0, 0)
        TxtOutput.Dock = DockStyle.Fill
        runPanel.Controls.Add(TxtOutput, 1, 0)
        _btnBrowseOutput.Text = "参照"
        runPanel.Controls.Add(_btnBrowseOutput, 2, 0)
        BtnRun.Text = "一括処理を実行"
        BtnRun.Width = 150
        runPanel.Controls.Add(BtnRun, 3, 0)
        root.Controls.Add(runPanel, 0, 3)
        AddHandler _btnBrowseOutput.Click, AddressOf OnBrowseOutput
        AddHandler BtnRun.Click, AddressOf OnRunClicked

        ' --- 結果一覧 ---
        LstResults.Dock = DockStyle.Fill
        LstResults.View = View.Details
        LstResults.FullRowSelect = True
        LstResults.Columns.Add("結果", 70)
        LstResults.Columns.Add("入力ファイル", 260)
        LstResults.Columns.Add("出力ファイル", 260)
        LstResults.Columns.Add("内容", 300)
        root.Controls.Add(LstResults, 0, 4)

        Controls.Add(root)

        Dim statusBar As New StatusStrip()
        Dim statusLabel As New ToolStripStatusLabel With {
            .Text = $"対応入力: {FormatHelper.SupportedInputText} / " &
                    $"対応出力: {FormatHelper.SupportedOutputText}。" &
                    "元画像は変更せず、同名ファイルも上書きしません。"}
        statusBar.Items.Add(statusLabel)
        Controls.Add(statusBar)
        LblStatus.Visible = False
    End Sub

    Protected Shared Function MakeLabel(text As String) As Label
        Return New Label With {.Text = text, .AutoSize = True,
                               .Margin = New Padding(6, 8, 2, 2)}
    End Function

    ' ---------- ファイル追加 ----------

    Protected Sub AddPaths(paths As IEnumerable(Of String))
        For Each p In paths
            If Not LstFiles.Items.Contains(p) Then LstFiles.Items.Add(p)
        Next
        UpdateCountStatus()
    End Sub

    Private Sub UpdateCountStatus()
        Text = $"画像一括工房 ({EditionGate.DisplayName}) - {LstFiles.Items.Count}件"
    End Sub

    Private Sub OnAddFiles(sender As Object, e As EventArgs)
        Using dlg As New OpenFileDialog With {
            .Multiselect = True,
            .Filter = If(EditionGate.IsPro,
                         "画像ファイル|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.webp;*.heic;*.heif|すべてのファイル|*.*",
                         "画像ファイル|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|すべてのファイル|*.*")}
            If dlg.ShowDialog(Me) = DialogResult.OK Then AddPaths(dlg.FileNames)
        End Using
    End Sub

    Protected Overridable Sub OnAddFolder(sender As Object, e As EventArgs)
        Using dlg As New FolderBrowserDialog With {
            .Description = "画像のあるフォルダを選んでください(直下のみ)"}
            If dlg.ShowDialog(Me) <> DialogResult.OK Then Return
            AddFolderFiles(dlg.SelectedPath, recursive:=False)
        End Using
    End Sub

    ''' <summary>フォルダ内の対応画像を一覧へ追加し、対応外の件数を知らせる。</summary>
    Protected Sub AddFolderFiles(folder As String, recursive As Boolean)
        Dim option_ = If(recursive, SearchOption.AllDirectories,
                         SearchOption.TopDirectoryOnly)
        Dim all = Directory.GetFiles(folder, "*", option_)
        Dim supported = all.Where(Function(f) FormatHelper.IsSupportedInput(f)).ToList()
        AddPaths(supported)
        Dim skipped = all.Count - supported.Count
        If skipped > 0 Then
            MessageBox.Show(Me,
                $"対応画像{supported.Count}件を追加しました。" &
                $"対応外{skipped}件は追加していません(対応入力: {FormatHelper.SupportedInputText})。",
                "フォルダ追加", MessageBoxButtons.OK, MessageBoxIcon.Information)
        End If
    End Sub

    Private Sub OnRemoveSelected(sender As Object, e As EventArgs)
        Dim selected = LstFiles.SelectedItems.Cast(Of Object)().ToList()
        For Each item In selected
            LstFiles.Items.Remove(item)
        Next
        UpdateCountStatus()
    End Sub

    Private Sub HandleDragEnter(sender As Object, e As DragEventArgs)
        If e.Data.GetDataPresent(DataFormats.FileDrop) Then
            e.Effect = DragDropEffects.Copy
        End If
    End Sub

    Private Sub HandleDragDrop(sender As Object, e As DragEventArgs)
        Dim paths = DirectCast(e.Data.GetData(DataFormats.FileDrop), String())
        Dim files As New List(Of String)()
        For Each p In paths
            If Directory.Exists(p) Then
                files.AddRange(Directory.GetFiles(p).
                    Where(Function(f) FormatHelper.IsSupportedInput(f)))
            Else
                files.Add(p)
            End If
        Next
        AddPaths(files)
    End Sub

    Private Sub OnBrowseOutput(sender As Object, e As EventArgs)
        Using dlg As New FolderBrowserDialog With {
            .Description = "出力先フォルダを選んでください(元画像とは別のフォルダ)"}
            If dlg.ShowDialog(Me) = DialogResult.OK Then
                TxtOutput.Text = dlg.SelectedPath
            End If
        End Using
    End Sub

    ' ---------- 処理 ----------

    ''' <summary>選べる出力形式。WebPは有料版のみ(HEIC出力は対応なし)。</summary>
    Protected Shared Function AvailableFormats() As OutputImageFormat()
        If EditionGate.IsPro Then
            Return {OutputImageFormat.Png, OutputImageFormat.Jpeg,
                    OutputImageFormat.Bmp, OutputImageFormat.WebP,
                    OutputImageFormat.KeepOriginal}
        End If
        Return {OutputImageFormat.Png, OutputImageFormat.Jpeg,
                OutputImageFormat.Bmp, OutputImageFormat.KeepOriginal}
    End Function

    Protected Function ReadBaseOptions() As BatchOptions
        Dim formats = AvailableFormats()
        Dim collisions = {CollisionPolicy.RenameWithSuffix, CollisionPolicy.Skip,
                          CollisionPolicy.Fail}
        Dim metadatas = {MetadataPolicy.StripAll, MetadataPolicy.KeepWithoutGps,
                         MetadataPolicy.KeepAll}
        Dim backgrounds = {-1, -16777216, -8355712} ' 白 / 黒 / グレー(ARGB)
        Return New BatchOptions With {
            .TargetWidth = CInt(NumWidth.Value),
            .AllowUpscale = ChkUpscale.Checked,
            .Format = formats(Math.Max(0, CmbFormat.SelectedIndex)),
            .JpegQuality = CInt(NumQuality.Value),
            .OutputFolder = TxtOutput.Text.Trim(),
            .Collision = collisions(Math.Max(0, CmbCollision.SelectedIndex)),
            .ApplyExifOrientation = ChkExifOrientation.Checked,
            .Metadata = metadatas(Math.Max(0, CmbMetadata.SelectedIndex)),
            .AlphaBackgroundArgb = backgrounds(Math.Max(0, CmbAlphaBackground.SelectedIndex))}
    End Function

    ''' <summary>有料版プリセット適用用に共通の安全設定を画面へ反映する。</summary>
    Protected Sub ApplySafetyOptions(collisionName As String, metadataName As String,
                                     applyExifOrientation As Boolean,
                                     alphaBackgroundName As String)
        Dim collisions = {"RenameWithSuffix", "Skip", "Fail"}
        Dim ci = Array.IndexOf(collisions, collisionName)
        If ci >= 0 Then CmbCollision.SelectedIndex = ci
        Dim metadatas = {"StripAll", "KeepWithoutGps", "KeepAll"}
        Dim mi = Array.IndexOf(metadatas, metadataName)
        If mi >= 0 Then CmbMetadata.SelectedIndex = mi
        ChkExifOrientation.Checked = applyExifOrientation
        Dim backgrounds = {"White", "Black", "Gray"}
        Dim bi = Array.IndexOf(backgrounds, alphaBackgroundName)
        If bi >= 0 Then CmbAlphaBackground.SelectedIndex = bi
    End Sub

    Protected Function AlphaBackgroundName() As String
        Dim backgrounds = {"White", "Black", "Gray"}
        Return backgrounds(Math.Max(0, CmbAlphaBackground.SelectedIndex))
    End Function

    Protected Function GetInputFiles() As List(Of String)
        Return LstFiles.Items.Cast(Of Object)().
            Select(Function(o) o.ToString()).ToList()
    End Function

    Protected Sub ShowResults(results As List(Of ProcessResult))
        LstResults.Items.Clear()
        For Each r In results
            Dim item As New ListViewItem(r.StatusText)
            item.SubItems.Add(Path.GetFileName(r.InputPath))
            item.SubItems.Add(If(String.IsNullOrEmpty(r.OutputPath), "-",
                                 Path.GetFileName(r.OutputPath)))
            item.SubItems.Add(r.Message)
            LstResults.Items.Add(item)
        Next
        Dim ok = results.Where(Function(r) r.Status = ProcessStatus.Success).Count()
        Dim skip = results.Where(Function(r) r.Status = ProcessStatus.Skipped).Count()
        Dim ng = results.Where(Function(r) r.Status = ProcessStatus.Failed).Count()
        MessageBox.Show(Me, $"完了: 成功{ok}件 / スキップ{skip}件 / 失敗{ng}件",
                        "処理結果", MessageBoxButtons.OK, MessageBoxIcon.Information)
    End Sub

    Private Async Sub OnRunClicked(sender As Object, e As EventArgs)
        Dim inputs = GetInputFiles()
        If inputs.Count = 0 Then
            MessageBox.Show(Me, "処理する画像を追加してください。", "確認",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If
        Dim options = ReadBaseOptions()
        Dim validation = ImageProcessor.ValidateOptions(options)
        If validation <> "" Then
            MessageBox.Show(Me, validation, "確認",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
            Return
        End If
        BtnRun.Enabled = False
        Try
            Dim results = Await RunBatchAsync(inputs, options)
            ShowResults(results)
        Catch ex As Exception
            MessageBox.Show(Me, $"処理に失敗しました: {ex.Message}", "エラー",
                            MessageBoxButtons.OK, MessageBoxIcon.Error)
        Finally
            BtnRun.Enabled = True
        End Try
    End Sub

    ''' <summary>一括処理本体。有料版はここを差し替える。</summary>
    Protected Overridable Function RunBatchAsync(inputs As List(Of String),
                                                 options As BatchOptions) As Task(Of List(Of ProcessResult))
        Return Task.Run(Function() ImageProcessor.ProcessMany(inputs, options))
    End Function

End Class
