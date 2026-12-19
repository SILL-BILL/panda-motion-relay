# 自宅検証用の独立PoC

製品Bake WindowのSecondary／Generic対応ではありません。既存E2-N／E2-Oの自作ハーネスを、入力指定と出力先を分離して移植した実験用コードです。有料ソース、SDK、素材、姿勢、生成Clipは同梱しません。

必ず保存済み原本とは別の、破棄可能な新規Unity Projectで実行してください。各入口は独立したEditorプロセスで起動し、結果を書いた後にEditorを終了します。未保存Sceneや普段の制作Projectで起動しないでください。既存出力を再利用せず試行ごとにProjectを複製します。

## Generic（Unity6）

`Generic` 内の自作C#をProjectの `Assets/Editor/HomeGeneric` へコピー。Unity Recorder5.1.3をProjectに導入します。これはCore依存ではありません。

メニュー **Tools → Panda Motion Relay Experiments → E2-N Generic PoC (isolated)** を実行します。同一骨格・Avatarなし・同じ名前のJointが3箇所ある人工Rigを自動生成し、階層パスで位置／Quaternion／Scale／Rootを採録、SampleAnimation／指定時刻Animator／Timelineで比較します。

出力：`Assets/LocalOnly/HomeGeneric` と `Evidence/HomeGeneric`。人工素材だけを新規生成します。Generic Driver/Targetの製品機能、異骨格リターゲット、通常実時間試験の代用ではありません。

## Secondary（Unity6／ライセンス済みMagica2.18.5のみ）

1. ライセンス済みMagica2.18.5、Timeline1.8.13、Recorder5.1.3と所有するテスト素材を、権限を変えず別途導入。SDK／有料ソースをこのリポジトリへコピーしません。
2. `Secondary` のC#を `Assets/Editor/HomeSecondary` へコピー。
3. 自分のモデルから**Magicaを持たない独立Rig Prefab**を作成。既存の身体＋52表情Clipは製品候補Bake Windowからローカルに作成するか、本人が保持する既存検証Clipを使います。
4. メニュー **Tools → Panda Motion Relay Experiments → Home Validation Inputs** を選び、Inspectorで入力を指定して保存します。
   - independentRig：ルートにAnimatorを持つ独立Prefab。元の内部Skeleton／一定Scaleを保持。
   - bodyFaceClip：身体53 Transform＋52表情の既存同一骨格Clip。位置／親条件は元のWorld→Root再生条件を維持。
   - secondaryClip：最初は空欄。採録後のHomeClipBakeが設定。
   - faceRendererPath：Animatorルートから顔Rendererへの相対パス。
   - hairPaths：同じ後ろ髪1本の5 Transformの相対パスを根元順に正確に指定。最初の親がHead。重複名の葉だけで検索しません。
5. Editorを閉じ、次の入口を**1つずつ別プロセスで**順に実行します。Unity HubのEditor実行ファイルに、`-projectPath <検証Project> -executeMethod <入口> -logFile <試行ログ>` を指定します。メソッド名は下表のとおり。正常終了まで待ち、GUI実行はGame Viewが描画される通常モードにします。`-batchmode`／`-nographics`は物理採録・通常再生には使いません。

| 順序 | executeMethod | 内容 |
|---|---|---|
| 1 | PandaMotionRelay.HomeValidation.OPrepare.Run | 身体用Timeline、空の試験Sceneを新規作成。secondary空欄で開始可能 |
| 2 | PandaMotionRelay.HomeValidation.OCapture.Run | 実物理の4秒warm-up後、全区間を順方向採録。6負荷／fps条件、数分を要する |
| 3 | PandaMotionRelay.HomeValidation.HomeClipBake.Run | Buffered60の実測Local P/Q/Sを50曲線に変換し、物理なし独立Rigで採録点を比較 |
| 4 | PandaMotionRelay.HomeValidation.OPrepare.Run | 採録Clipを別レイヤー／Trackへ設定。既存BodyOnlyを保護しBodyHairのみ新規作成 |
| 5 | PandaMotionRelay.HomeValidation.OReplay.Run | Animator／GameTime Timeline、目標24/30/60fpsを各1回通常再生、描画前後を採録 |
| 任意 | PandaMotionRelay.HomeValidation.OReplay.Movie | 別試行の目標30fps・Recorder Variableによる骨線Game View録画 |

Windowsも同じ引数です。実行ファイルはインストール済みEditorを指定してください。物理進行中に手動SeekやEvaluateを足しません。Recorder固定刻みを通常実時間の代用にしません。

`Assets/LocalOnly/HomeValidation` に設定と生成Clip／Timeline、`Evidence/HomeSecondary` に時刻・物理時計・更新数・GC・比較CSVと私有姿勢JSONが生成されます。**出力はローカル専用**。フル姿勢やClipを公開しないでください。

6条件：FullFlush60（重い採録の対照）、Buffered60、Buffered30、Buffered240（参照用目標で製品前提ではない）、BufferedStress60（90ms負荷1回）、Buffered30Budget（最大step要求6、実API上限5）。実Magicaは90Hz・既定3stepを別記録します。設定値は結果で確認し、表示fpsと物理更新率を混同しません。試行間の物理姿勢を同一真値として比較しません。

中止確認は別コピーで `PandaMotionRelay.HomeValidation.OCapture.Cancel`（warm-up後20件）。所有一時Actorを破棄し設定を戻す方式であり、稼働中clothの内部運動量を巻き戻す機能ではありません。失敗時はログを保存してそのコピーを停止し、新しいコピーからやり直します。サンプル容量は20000、超過を黙って欠落させません。

## 比較と限界

同一Clipの通常再生対SampleAnimationはAPI経路比較です。未知の採録点間の物理真値ではありません。元102.107ms区間の未観測姿勢を再構築できたとは扱いません。E2-Oの同一試行holdout／補間実験と私有の診断素材はローカルに保全し、この版には含めていません。比較に必要な時計診断は採録ハーネスに維持しました。

録画は骨線表示でモデルMeshを隠しています。実キャラの目視は生成Clipを新しい独立モデルへ通常再生し、身体Clipを別Track／レイヤーで合わせ、元の親・Root Motion・物理を二重適用せず確認してください。モデル上の最終品質、複数髪束、衝突、ライブRelay、Unity2022実物理、単一Clip製品統合は未検証です。

## 自宅側の集計

`python summarize.py <検証Project>` をこのフォルダの集計スクリプトへ対して実行すると、`Evidence/HomeSecondary/summary.json` に実fps・最大間隔・物理時計・再生差をまとめます。元のCSV／Poseはローカルに維持し、共有可否を確認してからサニタイズした要約だけを制作記録と比較してください。
