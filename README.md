# World Clock

A small floating clock for Windows that shows the time in several places at once. It is handy if you live in one time zone and have family, friends or work in another.

![World Clock showing India and local time](screenshot.png)

- Stays on top of other windows; drag it anywhere and it remembers the place
- In the way? Click **✕** on the clock to hide it. It comes back by itself after 5 minutes, or a time you choose
- Shows on every screen if you have more than one (or only the main one, if you prefer)
- Choose any time zones and give them your own names, such as "Mum" or "Office"
- Shows just the time, or the place name, day and month too; point at the clock to see whatever is hidden
- Adjusts for summer time automatically
- Lives in the tray, near the Windows clock
- One small `.exe`: no administrator rights, no internet access, no tracking

## Install

1. Download **WorldClock.exe** from the [latest release](https://github.com/jamsheerply/world-clock-widget/releases/latest).
2. Open it and choose **Yes** to install. (**No** runs it once without installing.)
3. Pick your time zones and press **Save**.

It is added to your Start menu and opens when you sign in to Windows.

> **Windows may say "Windows protected your PC".** This appears because the app is free and not code-signed. If you are happy to go ahead, choose **More info**, then **Run anyway**. You can also read the code and [build it yourself](#build-it-yourself).

Works on Windows 10 and 11. There is nothing else to install.

## Use

Click the blue clock icon in the tray to show or hide the clock. If you can't see the icon, click the **^** arrow on the taskbar first. Right-click the icon for the menu:

| Menu item | What it does |
|---|---|
| Show clock / Hide clock | Shows or hides it; a hidden clock keeps running in the tray |
| Reset position | Moves it back to the bottom right of each screen |
| Settings... | Add, remove or reorder time zones, show or hide names and dates, and choose how many seconds or minutes a hidden clock stays away (or untick it to keep it hidden). You can also turn off showing a clock on every screen |
| Open when I sign in | Turns automatic start on or off (installed version only) |
| Exit | Closes it completely |

To open it again, press the Windows key and type **World Clock**.

## Update or uninstall

- **Update:** download the new `WorldClock.exe`, open it and choose **Yes**. Your clocks are kept.
- **Uninstall:** go to **Settings > Apps > Installed apps**, find **World Clock** and choose **Uninstall**. This also removes your clock settings.

## Build it yourself

Download this repository and double-click `build.cmd`. It creates `WorldClock.exe` using the C# compiler that comes with Windows, so you don't need Visual Studio. All the code is in [WorldClock.cs](WorldClock.cs).

## License

[MIT](LICENSE): free for anyone to use, change and share.
