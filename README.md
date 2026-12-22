# PomoCat

A tiny Pomodoro timer for Mac and Windows with a pixel cat who lives on your screen. He walks along the bottom, climbs the walls and hangs from the top. He sleeps during breaks, celebrates finished sessions, and gets angry when you open a distracting site.

## Install on Windows

Needs Windows 10 or 11. There's nothing else to install.

1. Download `PomoCat-Windows.zip` from the Releases page, right-click it and choose **Extract All**.
2. Move **PomoCat.exe** wherever you like, such as your Desktop, and double-click it.
3. The first time, Windows may say it protected your PC, because the app isn't registered with Microsoft. Click **More info**, then **Run anyway**.

His icon is by the clock. Windows tucks new icons behind the **^** arrow; drag his out to keep it in view. To remove PomoCat, quit it and delete the file. Settings are in `%APPDATA%\PomoCat`.

## Install on Mac

Needs macOS 14 or later, on Apple silicon or Intel.

1. Download `PomoCat.zip` from the Releases page and unzip it.
2. Drag **PomoCat** into your Applications folder and open it.
3. The first time, macOS says it can't check the app, because it isn't registered with Apple. Open **System Settings > Privacy & Security**, scroll down, click **Open Anyway**, and confirm. You do this once per version.

For a desktop icon, hold Option and Command while dragging PomoCat from Applications to your Desktop.

### Or build it yourself

This skips the warning. It needs Apple's free Command Line Tools (`xcode-select --install`). In the project folder, run:

```sh
scripts/install.sh
```

It builds the app, puts it in Applications and adds a Desktop shortcut.

## Using it

- **Open the timer:** double-click the cat, or click his face in the menu bar (Mac) or by the clock (Windows).
- **Pet him:** move the pointer over him.
- **Pick him up (Mac):** drag him anywhere. Let go near a wall or the top of the screen and he grabs on; anywhere else, he drops to the floor. If he's angry, celebrating or asleep, he always drops.
- **Sessions:** 25 minutes of focus, then a 5-minute break that starts by itself. Every 4th break is 15 minutes. Change the times in Settings.
- **Cat size and display:** in Settings. If the cat is in the way, use **Hide Cat**.
- **Distracting sites:** edit the list under **Sites**. `youtube.com` covers all of YouTube; `reddit.com/r/all` covers only that part of Reddit.
- **Block Sites:** in Settings, off by default. On a Mac, it replaces listed sites with a "back to work" page during focus. The site may flash first, and text you hadn't saved on that page can be lost. On Windows, it covers the site until you leave it. The page underneath isn't changed, so a video can keep playing sound.

Site features work in Safari and Chrome on a Mac, and in Chrome, Edge and Firefox on Windows.

## Privacy

To notice distracting sites on a Mac, PomoCat needs your permission to "control" Safari or Chrome. It explains this before macOS asks. On Windows it reads the browser's address bar, and asks you first. If you say no, everything else still works.

It reads the address of the active tab only while a focus session is running and that browser is in front. Addresses are compared with your list in memory and forgotten. They are never saved, logged or sent, and the app has no networking code. Your settings stay on your computer.

## For developers

On a Mac:

```sh
scripts/test.sh          # run the tests
scripts/build-app.sh     # build build/PomoCat.app
scripts/package.sh       # build build/PomoCat.zip for a release
```

On Windows, with the [.NET SDK](https://dotnet.microsoft.com/download):

```powershell
dotnet build windows/Tests/Tests.csproj -c Release; build/windows-tests/PomoCatTests.exe
dotnet build windows/PomoCat.csproj -c Release    # makes build/windows/PomoCat.exe
```

GitHub also builds and tests the Windows version on every push that touches it, and tries it on a real desktop. `PomoCat-Windows.zip` and screenshots are attached to each run under **Actions**.

`Sources/PomoCatCore` holds the logic (sprites, cat behavior, timer, site list) and has no windows, so it's easy to test. `Sources/PomoCat` is the Mac app. `windows` is the Windows version, in C#: `windows/Core` is a port of `PomoCatCore`, so change the two together. Animation frames, timing and movement all come from `cat_sprites/cat_sheet.json`.

The font is [Press Start 2P](https://fonts.google.com/specimen/Press+Start+2P), under the SIL Open Font License (`Resources/PressStart2P-OFL.txt`).
