# Mouse Double Click Fix

A small Windows app for mouse buttons that register two clicks when you press them once.
Press each bad button 10 times and the app does the rest: it finds the fault, picks the setting, and filters out the extra clicks. It can fix one button or all five: left, right, middle, back and forward.

![Testing the left button](docs/testing.png)

Bad buttons turn green once they are fixed:

![Left and Forward fixed at the same time](docs/screenshot.png)

## Install

[![Download for Windows](docs/download.svg)](https://github.com/loudyowen027/mouse-double-click-fix/releases/latest/download/MouseDoubleClickFix.exe)

1. Click the button above to download `MouseDoubleClickFix.exe`.
2. Move the file from Downloads to a folder where it can stay, such as Documents. The app starts with Windows from wherever you keep it.
3. Double-click it. There is no installer and no setup.

**If Windows shows "Windows protected your PC":** click **More info**, then **Run anyway**. It appears because the app is not digitally signed.

Requires 64-bit Windows 10 or 11. It does not need administrator rights.

> **Antivirus warning:** Avast quarantined this app during development. It is an unsigned, unknown program that hooks the mouse and can start with Windows, which are also things malware does. The source is short, so you can read it and decide for yourself before allowing it in your antivirus, or [build it yourself](#build-from-source).

## Use

1. Open the app and click the picture of the mouse 10 times with the button that double clicks. The picture counts down for you.
2. That's it. If the button is faulty, the app turns on the fix and makes it start with Windows.
3. If another button double clicks too, press that one 10 times as well. Each button gets its own setting, and buttons that are fine are left alone.

You can close the window; the fix keeps running in the system tray. **Turn off** next to a button removes only that fix, and **Turn off all** appears when there is more than one. To stop the app, right-click the tray icon and choose **Exit**.

If the app says the button works fine, the fault may come and go, so try again when it happens.

The tray icon shows the state: **green** is on, **grey** is off or paused for a game, and **red** means Windows refused the mouse hook. Point at it for details. No icon means the app is not running.

### More options

Click **More options** to choose buttons and limits yourself, run a longer test of 20 clicks, see the timing of every click, or change the startup and game options.

![More options](docs/advanced.png)

## How it works

A worn switch loses contact for a moment, so the computer sees press, release, press. On the mouse this was written for, the false press came about 21 ms after the release, far quicker than a finger can manage.

The app ignores a press that arrives within the limit (50 to 100 ms when set by the test) after the same button was released. If you click very fast and real clicks go missing, lower the limit.

## Games and anti-cheat

By default the mouse hook is removed while a game is the active window. It comes back as soon as you switch to another window, even if the game is still running. Games are recognised by folder, such as `\steamapps\common\` or `\Games\`. Use **More options > Edit game list** to add your own, then restart the app.

- The app does not read or change game memory or files, does not open game processes, and does not generate clicks.
- **There is no guarantee about any anti-cheat.** The app does not hide itself, and the hook is active while a game runs in the background. To be safest, exit the app before playing.
- While you are in a game, the faulty button will double click again. To change this, clear **Pause while I play a game** in **More options**.

## Limitations

- This hides the symptom. The switch is still worn and may get worse, so use your warranty or replace the switch if you can.
- It does not fix a button that lets go while you hold it, for example when dragging.
- It may not work in programs running as administrator, or in programs that read the mouse directly.

## Uninstall

Turn off every fix, exit from the tray icon, then delete the exe and the folder `%LOCALAPPDATA%\MouseDoubleClickFix`.

## Build from source

Nothing has to be installed first. Click **Code > Download ZIP**, extract it, and run `build.cmd`. It uses the C# compiler included with Windows, runs the tests, and writes `build\MouseDoubleClickFix.exe`.

## License

[MIT](LICENSE)
