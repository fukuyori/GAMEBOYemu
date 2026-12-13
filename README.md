# GAMEBOYemu

An emulator of the Game Boy (DMG, 1989), written in Forth for [FORTH/Sigma](https://github.com/fukuyori/ForthSigma) (0.15.2 or later, the full version). The plan is [docs/PLAN.md](docs/PLAN.md) (in Japanese). [日本語](README.ja.md)

To play a game (`.gb`, a `.gbc` that runs on a DMG, or a `.zip` with one), from the repository root:

```
sigma emu/gb/play.fs game.gb
```

Keys, the gamepad, the tests and the speed: [docs/emu/gb](docs/emu/gb/README.md). The SM83 CPU: [docs/emu/sm83](docs/emu/sm83/README.md).

No games and no boot ROM are included: the emulator starts in the state the boot ROM leaves. MIT License.
