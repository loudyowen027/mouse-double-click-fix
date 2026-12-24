# Mouse Double Click Fix

A small Windows app for a mouse button that registers two clicks when you press it once.
It tests the button, works out a suitable setting, and filters out the extra clicks.

![Screenshot](docs/screenshot.png)

## Install

There is no ready-made download yet, so you build the app from source. It takes one step and nothing has to be installed first.

1. Click **Code > Download ZIP** on this page and extract it to a folder where it can stay.
2. Run `build.cmd`. It uses the C# compiler included with Windows, runs the tests, and writes `build\MouseDoubleClickFix.exe`.
3. Run `build\MouseDoubleClickFix.exe`.

Requires 64-bit Windows 10 or 11. It does not need administrator rights.

> **Antivirus warning:** Avast quarantined this app during development. It is an unsigned, unknown program that hooks the mouse and can start with Windows, which are also things malware does. The source is short, so read it and decide for yourself before allowing it in your antivirus.

## Use

1. Click **Calibrate** next to the button that misbehaves.
2. Press that button 20 times in the test area, slowly, about once per second.
3. Read the result:
   - **FAULTY**: extra clicks were found. The filter is turned on with a recommended limit.
   - **OK**: no double clicks were found. The fault may be intermittent, so try again when it happens.
   - **Unclear**: some presses were too close together to judge. Retry more slowly.
4. Press the button in the test area again. The log should no longer show `DOUBLE`.
5. Tick **Start with Windows** to keep the fix after a restart.

Closing the window keeps the filter running in the system tray. To stop it, right-click the tray icon and choose **Exit**.

## How it works

A worn switch loses contact for a moment, so the computer sees press, release, press. On the mouse this was written for, the false press came about 21 ms after the release, far quicker than a finger can manage.

The app ignores a press that arrives within the limit (50 to 100 ms when set by calibration) after the same button was released. If you click very fast and real clicks go missing, lower the limit.

## Games and anti-cheat

By default the mouse hook is removed while a game is running, and restored after the game closes. The app checks every 2 seconds and recognises games by folder, such as `\steamapps\common\` or `\Games\`. Use **Edit game list** to add your own, then restart the app.

- The app does not read or change game memory or files, does not open game processes, and does not generate clicks.
- **There is no guarantee about any anti-cheat.** The app does not hide itself, and the hook can stay active for about 2 seconds after a game starts. To be safest, exit the app before playing.
- While the filter is off, the faulty button will double click again.

## Limitations

- This hides the symptom. The switch is still worn and may get worse, so use your warranty or replace the switch if you can.
- It does not fix a button that lets go while you hold it, for example when dragging.
- It may not work in programs running as administrator, or in programs that read the mouse directly.

## Uninstall

Untick **Start with Windows**, exit from the tray icon, then delete the exe and the folder `%LOCALAPPDATA%\MouseDoubleClickFix`.

## License

[MIT](LICENSE)
