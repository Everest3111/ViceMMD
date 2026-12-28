# ViceMMD

**Your own MMD dances in GTA VI, with their song, their camera and a singing mouth.**

> **Based on [VI Emotes](https://github.com/skicarver522/VI-Emotes) by skicarver522 and the VI Emotes contributors (MIT).**
> The emote wheel, the engine that poses the body, the music player and the people who dance along come from version 2.0.1 of their mod.
> ViceMMD adds what is listed under [New in ViceMMD](#new-in-vicemmd). It isn't made or supported by them, so please report problems here.

ViceMMD is two things that work together:

| Part | What it does |
| --- | --- |
| **The mod** (`ViceMMD.asi`) | Plays your dances in the game, from a wheel or its own menu (**F6**) |
| **The ViceMMD Viewer** (Unity) | Finds the dances and songs in your Unity project, plays them together, and exports the ones you pick to the game |

> **There are no dances, songs, cameras, characters or game files here.** You bring your own. Most MMD motions, models and songs belong to somebody:
> check what their author allows, and credit them if you show the result.

> **Story mode only,** with your own copy of the game.

## New in ViceMMD

| Feature | What it does |
| --- | --- |
| **Only your dances** | The wheel and the menu show the dances you add, not the emotes of VI Emotes |
| **No menu mod needed** | It runs on ViceHook alone. [Kerosene](https://github.com/ACDevkit/Kerosene) is optional |
| **Its own menu** | F6, for keyboard and controller: dances, camera, music, crowd, wheel |
| **Dance camera** | Plays the camera made for a dance, and follows you when you walk. Off until you switch it on |
| **Song as the clock** | Dance and camera stay with the song, also when the game stutters |
| **Singing mouth** | The mouth opens with the song, for dances with a face |
| **Group dances** | People near you take the other parts of a dance for several dancers |
| **Live** | New dances show up while the game runs, and you can remove them in the menu |
| **Loading ahead** | Dances are read in the background, so a start doesn't stop the game |

## Status

Dances, songs, the camera, the wheel and the menu have been played in the game. Running without Kerosene (0.5.0) and reading camera files ahead (0.4.4) have only been tested outside it so far.
Long freezes were seen in two early sessions. The cause isn't known, and they haven't come back since.

## Install the mod

You need [ViceHook](https://github.com/0x000NULL/vicehook) 0.12.0 or newer and game version 1.0.2.1. There is no download of the
mod yet: [build it](#build) first.

1. Close the game and put `ViceMMD.asi` in your mods folder, beside `ViceHook.dll`.
2. Make a folder `ViceMMD` in the mods folder. The dances go there. (Used an older version? It keeps using `Kerosene\addons\local.vicemmd`.)
3. Take `VIEmotes.asi` out of the mods folder. Both change the same parts of the game, so ViceMMD stays off while VI Emotes is loaded.
4. Optional: for the wheel's pictures and sounds, copy the `ui` folder of the [VI Emotes download](https://github.com/skicarver522/VI-Emotes/releases) into `ViceMMD`. Without it
   the wheel is a plain dark circle without sounds.

**Which menu mod do I need?** None. ViceMMD draws its own wheel and menu and has its own dance camera. If you have Kerosene 0.13.5 or newer, it is also under its **Addons**, where you
can switch it off, and its hotkeys work. A menu that tells ViceHook when it opens closes ViceMMD's, so they aren't open together.

## Use the viewer

Made with Unity 2022.3. Import `ViceMMD-Viewer.unitypackage` from the [releases](https://github.com/Everest3111/ViceMMD/releases) with **Assets > Import Package**. A new menu, **ViceMMD**, shows up at the top.

You bring:

- a **humanoid character** as a prefab or model (Rig > Animation Type > Humanoid)
- **dances** as humanoid animation clips of 20 seconds or more. A `.vmd` file has to be converted to a Unity clip first
- **songs** as audio files in the project
- **[ffmpeg](https://ffmpeg.org)**, which converts the songs. It is found by itself when it is on your PATH

Then:

1. **ViceMMD > Viewer**, pick your character under **Dancer** and press **Scan**. Dances and songs are matched by number, name or length.
2. Click a dance to play it. If the song is off, move **Dance starts at**. That goes into the export too.
3. **+ Add this dance** puts it on the wheel, with a picture of that moment.
4. **Export** makes the game files in the project's `EmoteExport` folder, about 47 MB per dance.
5. Press **...** and choose the `ViceMMD` folder in your mods folder, once. Then **Send to game**. Files it replaces are backed up.

If the project has the VRChat SDK and your character has PhysBones, they move in the preview. The SDK isn't needed.

Song titles and dance cameras are optional: see [docs/FORMATS.md](docs/FORMATS.md).

## Use it in the game

| Do this | To |
| --- | --- |
| Hold **D-pad left** | Open the wheel. Pick with the stick, let go to dance |
| **F6** | Open the menu |
| Arrows or D-pad, **Enter** or **A** | Move and choose |
| **Q** and **E**, or **LB** and **RB** | Change the page |
| **Delete** or **X**, twice | Remove a dance. **Bring back removed dances** undoes it |

**D-pad left** is also the radio. **Dance wheel** in the menu gives the button back to the game. For a keyboard key, write it after
`wheel_key=` in `ViceMMD.ini`, or with Kerosene bind **Dance Wheel (Hold)** in its hotkeys. The menu's key is `menu_key` there, F1 to F12.

## Build

With Visual Studio 2022 or its Build Tools ("Desktop development with C++"), run `plugin\build.cmd`. The result is `plugin\out\ViceMMD.asi`.

The viewer needs no build: copy `viewer\ViceMMD Viewer` and its `.meta` file into your project's `Assets`.

## Credits

| Who | What |
| --- | --- |
| **[skicarver522 and the VI Emotes contributors](https://github.com/skicarver522/VI-Emotes)** | VI Emotes, which this mod is built on |
| [Ethan Aldrich](https://github.com/0x000NULL/vicehook) | ViceHook and its SDK |
| [ACDevkit and the Kerosene contributors](https://github.com/ACDevkit/Kerosene) | Kerosene, its addon API, and how the boxes and texts are drawn |
| [ScriptHook VI's NativeDB](https://github.com/modpapi/scripthook-vi) | Names of the game's functions (CC BY 4.0) |
| [Tsuda Kageyu](https://github.com/TsudaKageyu/minhook) | MinHook |
| [BlackStartx](https://github.com/BlackStartx/VRC-Gesture-Manager) | Gesture Manager, whose look the viewer's wheel follows |

## License

[MIT](LICENSE), like VI Emotes. Parts by others keep their own licenses: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

GTA VI, Grand Theft Auto and Rockstar Games are trademarks of Take-Two Interactive. This project isn't connected to them or endorsed by them.
