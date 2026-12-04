# AI2U Ending List in Pause Menu

[English](README.md)

Steam版『[AI2U: With You 'Til The End](https://store.steampowered.com/app/2880730/)』の**ポーズメニューに、現在の章のエンディング一覧を追加するMod**です。ステージを離れずに、エンディングの収集状況や説明を確認できます。

補助機能として、ポーズメニューの追加一覧と章入口の既存一覧に、未解放タイトルの表示／非表示ボタンを追加します。

どちらのボタンでも同じ表示設定を切り替えられます。初期状態では未解放タイトルを「???」で隠します。表示すると未解放のタイトルも読めるため、ネタバレを避けたい場合は非表示のまま使用してください。

## 必要環境

Windows 10/11 64ビットにインストールされたSteam版AI2U本編と、BepInEx 6 Unity Mono x64が必要です。動作確認環境はゲームBuild 25238544、BepInEx 6.0.0-be.791です。

## 導入・更新

### BepInExの導入（未導入の場合）

1. ゲームを終了します。
2. [BepInEx公式Bleeding Edge配布ページ](https://builds.bepinex.dev/projects/bepinex_be)を開き、**BepInEx Unity (Mono) for Windows (x64) games**のZIPをダウンロードします。ファイル名の `Unity.Mono-win-x64` が目印です。
3. SteamライブラリでAI2Uの［管理］→［ローカルファイルを閲覧］を開き、その中の **Gameフォルダー**を開きます。`AI2U - With you til the end.exe` がある場所です。
4. ダウンロードしたZIPを展開し、**中身すべて**をGameフォルダーへコピーします。`BepInEx` フォルダー、`winhttp.dll`、`doorstop_config.ini` などがゲームのEXEと同じ階層になるように配置してください。
5. SteamからAI2U本編を一度起動して終了します。`Game/BepInEx/config` が作成されたことを確認してください。

詳しくは[BepInEx公式のUnity Mono導入ガイド](https://docs.bepinex.dev/master/articles/user_guide/installation/unity_mono.html)を参照してください。

### このModの導入

1. ゲームを終了します。
2. SteamライブラリでAI2Uの［管理］→［ローカルファイルを閲覧］を開き、その中の **Gameフォルダー**を開きます。
3. 配布ZIPを展開し、中の **BepInExフォルダー**をGameフォルダーへコピーします。フォルダーの結合を求められた場合は結合してください。
4. SteamからAI2U本編を起動します。

配置後は次の構成になります。言語ファイルは9言語分すべてをコピーしてください。

```text
Game/BepInEx/plugins/AI2U.EndingListInPauseMenu.dll
Game/BepInEx/plugins/AI2U.EndingListInPauseMenu/Localization/*.json （9言語）
```

更新時もゲームを終了し、このModのDLLと言語ファイルを置き換えます。古いDLLを別名でplugins内に残さないでください。設定ファイルはそのまま使用できます。

## 操作と設定

ステージ内でポーズメニューを開くと、右側にエンディング一覧と未解放タイトルの表示／非表示ボタンが表示されます。このボタンは、心の庭から章を選んだ時に、章入口のエンディング一覧の下にも表示されます。アイコンにマウスポインターを重ねると説明を確認できます。

［未解放のタイトルを表示］をクリックすると、未解放のタイトルを表示します。ボタンが［未解放のタイトルを隠す］に変わり、クリックすると再び隠します。切替ボタンはマウスで操作します。表示設定は章入口とポーズメニューで共通です。

導入前のエンディング解放状況をそのまま利用できます。導入後にクリアし直す必要はありません。タイトルの表示切替では、エンディングの解放状況・アイコンの色・実績は変わりません。

表示設定は `Game/BepInEx/config/ai2u.endinglistinpausemenu.json` に保存し、次回起動で復元します。設定ファイルは初めて表示を切り替えた際に作成されます。通常はゲーム内のボタンだけで変更できます。

設定の読込に失敗した場合は元のファイルを保持し、タイトルを隠します。保存に失敗した場合は直前の表示設定を維持し、ボタンにエラーを表示します。設定を初期化する場合は、ゲーム終了後にこのMod専用ファイルを退避または削除してください。次回起動時は非表示になります。

ボタンの言語はゲームの表示言語に従います。中国語、英語、スペイン語、日本語、ドイツ語、ロシア語、アラビア語、ポーランド語、フランス語の翻訳を収録しています。エンディング名と説明はゲーム本体の翻訳を使用します。

## 一覧が表示されない場合

導入先がGameフォルダー内のBepInExであることと、DLL・9言語分のファイルが上記の配置になっていることを確認してください。エラーの詳細は `Game/BepInEx/LogOutput.log` に記録されます。

## 削除

ゲームを終了し、次のファイルとフォルダーを削除してください。

- `Game/BepInEx/plugins/AI2U.EndingListInPauseMenu.dll`
- `Game/BepInEx/plugins/AI2U.EndingListInPauseMenu/`

表示設定も削除する場合は、`Game/BepInEx/config/ai2u.endinglistinpausemenu.json` を削除してください。

## 開発・動作確認

OpenAI Codexの支援を受けて開発しました。Mod作者が実ゲームで動作確認を行いました。

## ライセンス

Copyright 2026 KwaiBird

PolyForm Noncommercial License 1.0.0。利用条件は同梱の `LICENSE.txt` と `NOTICE.txt` を参照してください。

ゲームおよびそのコンテンツに関するすべての権利は、それぞれの権利者に帰属します。第三者製コンポーネントの権利は、それぞれの所有者に帰属します。
