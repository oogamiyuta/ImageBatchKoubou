' 無料版/有料版の出し分け(無料版ビルド)。
' 無料版: 一括リサイズ(幅指定・比率維持)、形式変換(PNG/JPEG/BMP)、
' JPEG品質指定、出力先指定、処理結果一覧。
' 有料版(BOOTHで販売予定): 透かし文字入れ、プリセット保存/切替、
' 出力ファイル命名パターン、複数サイズ一括出力、サブフォルダ再帰。
' 有料版の実装はこのリポジトリには含まれず、無料版では案内表示のみ行う。
' 版はビルドで固定され、実行時の切替はない。

Public Enum Edition
    Free = 0
    Pro = 1
End Enum

Public Module EditionGate

    Public ReadOnly Property Current As Edition
        Get
            Return Edition.Free
        End Get
    End Property

    Public ReadOnly Property IsPro As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property DisplayName As String
        Get
            Return "無料版"
        End Get
    End Property

    ' --- 有料版のみ(無料版では案内表示だけ) ---
    Public ReadOnly Property CanWatermark As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanPreset As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanNamingPattern As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanMultiSize As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanRecursive As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanParallelBatch As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanWebpHeic As Boolean
        Get
            Return False
        End Get
    End Property

    Public ReadOnly Property CanPresetShare As Boolean
        Get
            Return False
        End Get
    End Property

End Module
