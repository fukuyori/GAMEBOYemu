# GAMEBOYemu

ゲームボーイ（DMG、1989年）のエミュレーターです。[FORTH/Sigma](https://github.com/fukuyori/ForthSigma)（0.15.2 以降、フル版）の Forth で書いています。計画は [docs/PLAN.md](docs/PLAN.md)。[English](README.md)

ゲーム（`.gb`、DMG でも動く `.gbc`、それを1つ入れた `.zip`）で遊ぶには、リポジトリの一番上で：

```
sigma emu/gb/play.fs game.gb
```

SAVESYS で単独の実行ファイルを作るには（`dist/gameboy`、Windows では `dist/gameboy.exe`。ソースのファイルなしで動く。作った sigma と同じ OS と CPU で動く）：

```
sigma scripts/build-exe.fs [FILE]
dist/gameboy game.gb
```

キー、ゲームパッド、試験、速さは [docs/emu/gb](docs/emu/gb/README.ja.md)、CPU の SM83 は [docs/emu/sm83](docs/emu/sm83/README.ja.md)。

ゲームとブート ROM は入っていません。ブート ROM が終わった時の状態から始めます。MIT ライセンス。
