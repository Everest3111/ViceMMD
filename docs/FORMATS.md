# Files

## In the game folder

Everything is in `mods\ViceMMD`, or in `mods\Kerosene\addons\local.vicemmd` if an older version made that and there is no `mods\ViceMMD`. The viewer makes all of it.

| File | What it is |
| --- | --- |
| `own_emotes.txt` | The list of dances, UTF-8, one per line |
| `poses\<id>.vian` | The dance: VI Emotes' clip format, version 4 |
| `poses\<id>-p2.vian`, `-p3` ... | The other dancers of a group dance |
| `poses\<id>.vcam` | Optional: the camera |
| `poses\<id>.vface` | Optional: the face |
| `rdr\<id>\intro.wav` | The song, 16-bit WAV |
| `rdr\<id>\icon.png` | The picture on the wheel |
| `ViceMMD.ini` | The settings, written by the menu |

A line of `own_emotes.txt` has the id, the name and the length in seconds, with a tab between them. A group dance has a fourth part: the other dancers and how far to the right and in front of you they stand, in metres.

```
my_dance	My Dance	180.0
our_dance	Our Dance	200.0	p2,1.20,0.00;p3,-1.20,0.00
```

A line that starts with `#removed` and a tab is a dance removed in the menu.

**`.vcam`**, little-endian: `VCAM`, version `1` (uint32), frames per second (float), number of frames (uint32). Then 8 floats per frame: right, forward and up in metres from the ground
under the dancer (for legs of 0.86 m), pitch, roll and yaw in degrees, field of view, and 1 where the picture cuts.

**`.vface`**, little-endian: `VFAC`, version `1` (uint32), frames per second (float), number of frames (uint32), number of channels (uint32). Then one byte (0 to 255) per channel and frame:
a, i, u, e, o, blink, wink left, wink right, smile, happy, angry, sad. The mod uses only the mouth so far.

## In the Unity project, optional

Both files can be anywhere in `Assets`. They belong to dances by **number**: the number a clip's name starts with, such as `12_MyDance.anim`.

`SongTitles.json` gives the numbers a title and credits:

```json
{ "songs": [ { "number": 12, "title": "My Dance", "artist": "Artist", "motion": "Who made the motion", "camera": "Who made the camera" } ] }
```

`DanceCameras.json` gives the numbers a camera: a chain of nodes from the outside in, some moved by an animation clip. `clip` is the GUID in the clip's `.meta` file, or empty. The last node is the camera
itself, and its clip can animate the field of view.

```json
{ "rigs": [ { "number": 12, "nodes": [
  { "name": "Pivot", "position": { "x": 0, "y": 0, "z": 0 }, "rotation": { "x": 0, "y": 0, "z": 0, "w": 1 }, "scale": { "x": 1, "y": 1, "z": 1 }, "clip": "guid of the movement" },
  { "name": "Camera", "position": { "x": 0, "y": 0, "z": 0 }, "rotation": { "x": 0, "y": 0, "z": 0, "w": 1 }, "scale": { "x": 1, "y": 1, "z": 1 }, "clip": "guid of the zoom" }
] } ] }
```
