# Adding your own animals

You can add as many animals as you like. They need no programming, only pictures.

## Quick start

1. In DeskDuck, open **Settings → Character → Open folder**.
2. Create a folder in it. Its name is the name of the animal, for example `Owl`.
3. Add at least `idle.gif` (see below).
4. Choose **Reload**, select the animal and save.

The folder is `%LocalAppData%\DeskDuck\Characters`. For example:

```text
Characters
└── Owl
    ├── idle.gif
    ├── walk-left.gif
    ├── walk-right.gif
    └── held.gif
```

## The pictures

| File | When it is shown | Idea for the animation |
|---|---|---|
| `idle.gif` (**required**) | The animal sits or waits. This is also the picture in the settings. | Breathing, blinking, moving its tail |
| `walk-left.gif` | It walks to the left. | 4 to 8 pictures of a walking cycle, seen from the side |
| `walk-right.gif` | It walks to the right. | `walk-left.gif`, mirrored |
| `held.gif` | You drag it with the mouse. | Wiggling its legs, looking surprised, floating in a bubble |

If a file is missing, `idle` is used instead. PNG files with the same names also work, but they are not animated. If both exist, the GIF is used.

## Recommended format

| Property | Recommendation | Reason |
|---|---|---|
| Size | 200 × 200 pixels, the same for all four files | The animal is shown at 50 × 50. At a scaling of 200 %, this is 100 × 100 pixels. |
| Background | Transparent | Otherwise, a box would walk across the desktop. |
| Feet | At the same height in all four files | Otherwise, the animal jumps when it starts to walk. |
| Frames | 2 to 30, with 80 to 150 ms each | Looks smooth and stays small. |
| File size | Less than 500 KB | Large files make the app slow. One picture of an earlier version had 2000 × 2000 pixels and 88 MB. |

GIF files only know "transparent" and "not transparent". An outline in a dark color looks better than soft edges, which can get a light border.

## Where to find pictures

- **Draw them yourself**, for example with [Piskel](https://www.piskelapp.com/) (free, in the browser), [LibreSprite](https://libresprite.github.io/) (free) or Aseprite. All of them can export GIF files with a transparent background.
- **Use free collections** such as [OpenGameArt](https://opengameart.org/) or [itch.io](https://itch.io/game-assets/free). Always check the license. `CC0` allows everything. `CC-BY` requires you to name the author.
- **Extend the drawing script.** The six pixel animals were drawn with `eng/characters/draw.py` (Python with Pillow) only for this project.

Pictures of well-known characters from games, films or comics are usually protected. Do not publish them together with the app.

## Adding an animal to the app itself

1. Add the four files in `src/DeskDuck.Desktop/Assets/Characters/<id>/`.
2. Add the ID in `Character.IncludedIds` and its name in `Character.GetIncludedName`.
3. Add the name in all five language files in `src/DeskDuck.Core/Localization`, and in `Strings.cs`.

Tests check that all files and names exist, and that the files are not too large.
