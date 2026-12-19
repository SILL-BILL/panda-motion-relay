# 自宅PC検証版 — 1.0.5-home.1

これは本人の実機・目視検証用ブランチです。正式採用、main統合、Releaseではありません。

## 取得と版の照合

```sh
git clone --branch codex/home-validation-e2n-secondary --single-branch https://github.com/SILL-BILL/panda-motion-relay.git
git -C panda-motion-relay rev-parse HEAD
```

制作記録で報告された先端SHAと照合します。既存の作業コピーは切り替えず、新しいフォルダを使ってください。

Unity ProjectとUPMリポジトリは兄弟配置にします（ProjectをUPMの内側へ置きません）。Unity 6000.0.84f1の新しいProjectから、Package ManagerのAdd package from diskでこのリポジトリのpackage.jsonを選ぶか、Packages/manifest.jsonに以下を設定します。

```json
"com.sillbill.panda-motion-relay": "file:../../panda-motion-relay"
```

Package Managerと **Tools → Panda Motion Relay → Bake Humanoid to Generic** の右上に、両方とも `1.0.5-home.1` が表示されることを確認します。正本はpackage.jsonで、Windowは読み込み済みAssemblyのPackageInfo.versionを表示します。別のコピーを読んでいる場合はPackage Managerの解決先を修正します。

最小対応はUnity 2022.3.22f1のままです。Unity6はTimeline1.8.13、2022.3はTimeline1.7.6で検証します。MagicaはCore UPMの依存に追加していません。

## 身体＋表情Bakeの入口

必要な私有テスト素材は、既存制作記録のDriveから所有者権限／各素材の利用許諾に従って別途導入します。この公開リポジトリに素材・生成Clip・既存姿勢はありません。旧Projectを上書きせず検証コピーを使います。

1. 元MasterとRelayのDirector／Bindingを確認。Source本体・親・Animatorは全区間Active、隠す場合はRendererのみOFF。Activation Trackは検証コピーで切り分けます。
2. Edit Modeで意図した非ゼロを含む初期表情を設定し、Play Modeへ入ります。途中で初期値を変えた場合はPlay Modeへ入り直します。
3. Bake WindowでRelay Director／必要ならEvaluation Director（Master）を指定。
4. World — Record Motion to Root、Sample Motion Near Cuts ON、Include BlendShapes ON、Restore Initial Weights ON、まずOptimal Reduction 0を選択。
5. **Bake to New Animation Clip** から新しい `.anim` へ保存。独立モデルでAvatar None、元の親移動／Constraint／Root Motionの二重適用を避けます。World→RootのTimeline再生はRemove Start Offset OFF。
6. Fresh、Sourceの全区間通常再生後、同じPlay Modeでの連続Bake、中止を比較。初期Weightを全0と仮定しません。身体・開口・閉眼・切替・Gap・終端を本人が確認してください。

Localは元の親動作が必要です。位置／回転／Weightの数値差と目視品質、通常再生と厳密float Cutは別判定です。

## 含む候補・既知の制限

- 既存Optimal Reductionキャンセル修正を含む基点から作成。
- E2-Mの身体＋BlendShape同一Clip採録、素材fpsに応じた切替前後の局所採録、Quaternion一括書込。
- E2-NのPlay Mode入り口の実Weightを使う疎な表情曲線の履歴回復。成功／取消／例外の公開Scene状態復元。内部Graphキャッシュや実物理の運動量の完全復元ではありません。
- BlendShapeはAnimator相対Renderer PathとShape名の完全一致。表情のRuntime Relayは未実装。
- 単一Clipの標準Animator／TimelineはCut直前の最終floatで後続値を先取りする既知不合格が残ります。境界外のMaster対Bake補間差も残ります。品質要件は緩和していません。
- Secondary／Genericは下記独立PoCで、製品Bake Windowへ未統合。異骨格、複数髪束、衝突品質、ライブRelay、Unity2022実物理、FBX開発は今回の追加機能ではありません。
- 品質警告／ステータスUIは追加していません。今回追加した常設表示はバージョンのみです。

## 任意導入PoC

`Validation~` はUnityが自動Importしない任意実験用コードです。Coreの実装やSamplesとして自動有効になりません。導入・実行は [Validation~/README.md](Validation~/README.md) を参照してください。出力ログにはローカルの階層・姿勢が含まれるため、Gitや公開共有に追加しないでください。

## 自宅で残す比較

Unity／Timeline／Magica版、読み込まれたPMR版とGit SHA、素材のローカルSHA、設定、実fps、最大採録間隔、clip/物理時計、所要時間、目視所感を記録します。別試行の物理軌道を同一真値とは扱いません。公開に出せるのはサニタイズしたコード・手順のみです。

## Neo太郎での確認と自宅側の残確認

Unity 6000.0.84f1／2022.3.22f1で既存214件が全件成功。両版で実Bake Windowのバージョン表示と、実ボタン→新規保存を確認しました。読み込みPackageInfo.versionとpackage.jsonは一致しています。自宅PCの表示一致・Windows環境・実キャラの目視採否は本人確認待ちです。

元の実素材で初期Squintを37に設定した場合でも、既存E2-Nと同じくfresh Bake結果はUnity6で0、2022.3で37でした。原因未確定の版間差を維持し、非ゼロ初期値の全実素材保証とは扱いません。自動テストでの人工的な疎な表情曲線と実素材の評価を区別してください。
