<h1 align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/logo-dark.png">
    <img src="docs/images/logo-light.png" width="420" alt="ViceMMD">
  </picture>
</h1>
<p align="center"><b>Your own MMD dances in GTA VI, with their song, their camera and a singing mouth.</b><br>With a viewer for Unity that plays your dances and sends the ones you pick to the game.</p>
<p align="center">
  <a href="#what-it-does">What it does</a> ·
  <a href="#what-you-need">What you need</a> ·
  <a href="#install">Install</a> ·
  <a href="#use-the-viewer">The viewer</a> ·
  <a href="#using-it">Using it</a> ·
  <a href="#known-issues">Known issues</a> ·
  <a href="#troubleshooting">Troubleshooting</a> ·
  <a href="#build">Build</a>
</p>

<p align="center">
  <a href="https://github.com/Everest3111/ViceMMD/releases/tag/v0.5.0-rc1"><img src="docs/badge-v0.5.0-rc1.svg" alt="Pre-release: v0.5.0-rc1"></a>
</p>

> **Based on [VI Emotes](https://github.com/skicarver522/VI-Emotes) by skicarver522 and the VI Emotes contributors (MIT).**
> The emote wheel, the engine that poses the body, the music player and the people who dance along come from version 2.0.1 of their mod.
> ViceMMD adds what is listed under [What it does](#what-it-does). It isn't made or supported by them, so please report problems here.

> **This is a pre-release.** Get it under [Releases](https://github.com/Everest3111/ViceMMD/releases).

> **There are no dances, songs, cameras, characters or game files here.** You bring your own. Most MMD motions, models and songs belong to somebody:
> check what their author allows, and credit them if you show the result.

> **Story mode only,** with your own copy of the game.

ViceMMD is two things that work together:

| Part | What it does |
| --- | --- |
| **The mod** (`ViceMMD.asi`) | Plays your dances in the game, from a wheel or its own menu (**F6**) |
| **The ViceMMD Viewer** (Unity) | Finds the dances and songs in your Unity project, plays them together, and exports the ones you pick to the game |

## What it does

**Dancing**

| Feature | What it does |
| --- | --- |
| **Only your dances** | The wheel and the menu show the dances you add, not the emotes of VI Emotes |
| **Dance camera** | Plays the camera made for a dance, and follows you when you walk. Off until you switch it on |
| **Song as the clock** | Dance and camera stay with the song, also when the game stutters |
| **Body and camera in step** (new) | Both show the same moment in each frame. On; can be switched off |
| **Beat effect** (new) | A screen effect pulses with the song's bass. Three to pick from, with a strength. Off until you pick one |
| **Singing mouth** | The mouth opens with the song, for dances with a face |
| **Group dances** | People near you take the other parts of a dance for several dancers |

**Around it**

| Feature | What it does |
| --- | --- |
| **No menu mod needed** | It runs on ViceHook alone (new in 0.5.0). [Kerosene](https://github.com/ACDevkit/Kerosene) is optional |
| **Its own menu** | F6, for keyboard and controller: dances, camera, music, crowd, wheel |
| **Live** | New dances show up while the game runs, and you can remove them in the menu |
| **Loading ahead** | Dances are read in the background, so a start doesn't stop the game |

## What you need

| Needed | Details |
| --- | --- |
| The game | Build **1.0.2.1** |
| [ViceHook](https://github.com/0x000NULL/vicehook) | 0.12.0 or newer. Loads the mod |
| Dances of your own | Made with the viewer: see [Use the viewer](#use-the-viewer) |
| [Kerosene](https://github.com/ACDevkit/Kerosene) | Optional, 0.13.5 or newer |

## Install

1. **Close the game.**
2. Download `ViceMMD-0.5.0-rc1.zip` from [Releases](https://github.com/Everest3111/ViceMMD/releases) and put `ViceMMD.asi` in your mods folder, beside `ViceHook.dll`.
3. Make a folder `ViceMMD` in the mods folder. The dances go there. (Used an older version? It keeps using `Kerosene\addons\local.vicemmd`.)
4. Take `VIEmotes.asi` out of the mods folder. Both change the same parts of the game, so ViceMMD stays off while VI Emotes is loaded.
5. Optional: for the wheel's pictures and sounds, copy the `ui` folder of the [VI Emotes download](https://github.com/skicarver522/VI-Emotes/releases) into `ViceMMD`. Without it
   the wheel is a plain dark circle without sounds.

**Which menu mod do I need?** None. ViceMMD draws its own wheel and menu and has its own dance camera. With Kerosene it is also under its **Addons**, where you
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

## Using it

| Do this | To |
| --- | --- |
| Hold **D-pad left** | Open the wheel. Pick with the stick, let go to dance |
| **F6** | Open the menu |
| Arrows or D-pad, **Enter** or **A** | Move and choose |
| **Q** and **E**, or **LB** and **RB** | Change the page |
| **Delete** or **X**, twice | Remove a dance. **Bring back removed dances** undoes it |

**D-pad left** is also the radio. **Dance wheel** in the menu gives the button back to the game. For a keyboard key, write it after
`wheel_key=` in `ViceMMD.ini`, or with Kerosene bind **Dance Wheel (Hold)** in its hotkeys. The menu's key is `menu_key` there, F1 to F12.

## Known issues

| What | Details |
| --- | --- |
| **The camera can look uneven** | Mostly at a low frame rate, also with frame generation: the camera moves once for each frame the game draws itself. **Body and camera in step** is new and may not change it |
| **Beat effect** | New. The effects are the game's own and were made for other scenes, so how they look differs |
| **Running without Kerosene** | New in 0.5.0 and so far mostly tested outside the game |
| **Long freezes** | Seen in two early sessions. The cause isn't known, and they haven't come back since |

## Troubleshooting

The mod writes to `ViceHook.log` in the mods folder, on lines with ViceMMD.

| You see | What it means |
| --- | --- |
| Nothing happens, no ViceMMD lines | The file isn't in the folder ViceHook loads from, or ViceHook isn't running |
| `failed to initialize pose engine on this game build` | Another game version than 1.0.2.1, or another mod changed the same place |
| ViceMMD stays off | `VIEmotes.asi` is still in the mods folder |
| The wheel is empty | No dances in the `ViceMMD` folder yet |

When you report a problem, say your game and ViceHook versions, what you were doing, and add the ViceMMD lines from the log. Look through them first
and leave out anything private. Don't attach game files.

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

ViceMMD is built with the help of AI tools and tested in the game by its author.
