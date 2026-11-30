# EarTrumpet Taskbar Middle-Click Mute Fork

This repository is a fork of [EarTrumpet](https://github.com/File-New-Project/EarTrumpet) with an additional taskbar mute workflow.

The fork adds a configurable action that lets you middle-click a running app icon on the Windows taskbar to toggle that app's mute state without opening the EarTrumpet flyout.

![EarTrumpet Screenshot](./Graphics/1.gif)

## Download
You can download at [Release page](https://github.com/sino87/EarTrumpet/releases)

## Configuration

Launch `EarTrumpet.exe`

1. Open `Settings`
2. Open `Mouse`
3. Enable `Middle-click on a taskbar app icon to toggle mute`

The option is off by default to avoid changing standard taskbar behavior unless explicitly enabled.

Middle-click an identified running app on the main or secondary taskbar to mute or unmute its audio across all output devices. If some outputs are muted and others are not, the next click mutes them all.

Handled clicks suppress the taskbar's "open new instance" action, including when the app has no audio session. Pinned apps without open windows retain their normal behavior. Buttons whose app cannot be identified are not handled.

## Supported Operating Systems

* Windows 10 1803 or later
* Windows 11

## Building

[Compiling EarTrumpet](./COMPILING.md)

The generated binaries are placed under `Build\Debug` or `Build\Release` depending on the selected configuration.
