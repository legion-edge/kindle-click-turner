# Kindle Click Turner

新しい Windows 版 Kindle で、小さな矢印を狙わず漫画のページをめくるための非公式ツールです。
**左半分を左クリックで次へ、右半分を左クリックで前へ。** 右綴じの漫画向けです。

## 使い方
1. [Releases](https://github.com/legion-edge/kindle-click-turner/releases/latest) から Windows x64 用 ZIP を取得して展開し、KindleClickTurner.exe を起動します。
2. Microsoft Store 版 Kindle で漫画を開き、**Ctrl+Alt+Shift+K** で有効化。同じキーで停止します。K が競合する場合は J が予備キーです。通知領域から「5秒後に開始」も選べます。
3. 本棚ではクリックを変換せず待機。本を開くと自動で再開し、別のアプリに切り替えると停止します。

## 対応と制限
- Windows 11 x64、Microsoft Store 版 Kindle 1.2.4426.0 で検証。旧 Kindle for PC、ブラウザ版、Mac、Windows ARM は対象外。
- 全画面での左右クリックと、本棚や別アプリから通常表示の読書画面に戻ったときの再開を実機で確認済み。
- 上下の操作バーは対象外。本文の選択やリンク操作をするときは一時停止してください。左綴じでは進む・戻るの向きが逆になります。
- Kindle のアクセシビリティ情報で読書画面を判定し、クリックを矢印キーに変換します。画面・本文のキャプチャ、電子書籍ファイルへのアクセス、入力の記録、ネット通信は行いません。
- インストール・管理者権限は不要ですが、実行ファイルは未署名です。組織の保護設定は変更せず、所属先のルールに従ってください。

## ソースからビルド
このフォルダで Windows PowerShell から実行します。Windows 標準の .NET Framework 4.x の C# コンパイラを使用します。

~~~powershell
.\build.ps1
~~~

出力先は dist/KindleClickTurner.exe。ビルド時にクリック範囲・左右の割り当て・入力データ構造の自己テストも行います。

Amazon および Kindle はそれぞれの権利者の商標です。このツールは Amazon とは関係ありません。