# PomoCat

A tiny Pomodoro timer for Mac with a pixel cat who lives on your screen. He walks along the bottom, climbs the walls and hangs from the menu bar. He sleeps during breaks, celebrates finished sessions, and gets angry when you open a distracting site.

## Install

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

- **Open the timer:** double-click the cat, or click his face in the menu bar.
- **Pet him:** move the pointer over him.
- **Sessions:** 25 minutes of focus, then a 5-minute break that starts by itself. Every 4th break is 15 minutes. Change the times in Settings.
- **Cat size and display:** in Settings. If the cat is in the way, use **Hide Cat**.
- **Distracting sites:** edit the list under **Sites**. `youtube.com` covers all of YouTube; `reddit.com/r/all` covers only that part of Reddit.
- **Block Sites:** in Settings, off by default. During focus it replaces listed sites with a "back to work" page. The site may flash first, and text you hadn't saved on that page can be lost.

Site features work in Safari and Chrome.

## Privacy

To notice distracting sites, PomoCat needs your permission to "control" Safari or Chrome. It explains this before macOS asks. If you say no, everything else still works.

It reads the address of the active tab only while a focus session is running and that browser is in front. Addresses are compared with your list in memory and forgotten. They are never saved, logged or sent, and the app has no networking code. Your settings stay on your Mac.

## For developers

```sh
scripts/test.sh          # run the tests
scripts/build-app.sh     # build build/PomoCat.app
scripts/package.sh       # build build/PomoCat.zip for a release
```

`Sources/PomoCatCore` holds the logic (sprites, cat behavior, timer, site list) and has no windows, so it's easy to test. `Sources/PomoCat` is the app. Animation frames, timing and movement all come from `cat_sprites/cat_sheet.json`.

The font is [Press Start 2P](https://fonts.google.com/specimen/Press+Start+2P), under the SIL Open Font License (`Resources/PressStart2P-OFL.txt`).
