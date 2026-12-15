# インストーラー手順(無料版)

セットアッププロジェクト `ImageBatchKoubouSetup.vdproj` を同梱しています。
ビルドには Visual Studio(VS18想定)と
「Microsoft Visual Studio Installer Projects」拡張機能が必要です。

## 手順

1. `build.ps1` を実行し、`publish/` に実行ファイル一式を作ります
   (selftestも一緒に実行されます)。
2. Visual Studioで `ImageBatchKoubouSetup.vdproj` を開きます。
   初回は不足しているファイル参照(publish配下)を確認し、
   必要なら「アプリケーション フォルダー」へ publish の中身を追加します。
3. Release構成でビルドすると、MSIインストーラーが生成されます。
4. 生成したMSIを実機でインストールし、起動と一括処理を確認します。

## 注意

- 動作には .NET 10 Desktop Runtime (x64) が必要です。
  未導入のPCでは、Microsoft公式サイトからの導入を案内してください。
- vdprojはVisual Studioのバージョンにより開き直し時の変換が
  入る場合があります。変換後はProductNameや出力先を再確認してください。
- このリポジトリ作成時点では、vdprojの実ビルドとMSIの実機確認は
  未実施です(手順記録まで)。
