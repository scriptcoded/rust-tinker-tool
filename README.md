**Tinker Tool** lets you move, rotate and scale placed objects with on-screen handles, like the transform tools in a 3D editor.

![Tinker Tool in use](showcase.webp)

## Features

* Move along one axis, across a plane, or freely
* Rotate around each axis
* Scale one axis, two axes or all three (needs Entity Scale Manager)
* World, local and scale modes, with the pivot at the object's origin or center
* Surface snap: drag the center sphere to set an object against whatever you aim at
* Snapping with Shift and fine adjustment with Ctrl
* Right click menu with exact values, copy and paste, duplicate, delete and drop to ground
* Hint panel showing the selected object and the available controls
* Configurable steps and limits, and translatable text

## Requirements

[Entity Scale Manager](https://umod.org/plugins/entity-scale-manager) by WhiteThunder is needed for scaling. Without it, scale mode and the scale buttons and fields are switched off, and everything else works.

## Getting started

1. Grant yourself a permission, unless you are a server admin.
2. Type `/tinker` to get the tool, a pipe tool named "Tinker Tool".
3. Left click an object to select it, then drag a handle.

## Permissions

Server admins have all of them.

* `tinkertool.use` -- Edit objects you placed yourself
* `tinkertool.any` -- Edit any object
* `tinkertool.duplicate` -- Duplicate objects, which creates them for free
* `tinkertool.delete` -- Delete objects, including anything inside them

`duplicate` and `delete` only work on objects that `use` or `any` lets you edit.

## Chat commands

* `/tinker` -- Get the tool
* `/tinker mode` -- Switch between world, local and scale mode
* `/tinker drop` -- Drop the selected object to the ground
* `/tinker rate` -- Show how often the handles are redrawn, and what it costs performance wise

## Controls

| Input | Action |
|---|---|
| Left click | Select an object, or deselect on the ground or sky |
| Left drag on a handle | Move, rotate or scale |
| Right click | Select an object and open its menu |
| Right hold on a handle | Reset that value |
| R | Switch mode |
| Shift while dragging | Snap |
| Ctrl while dragging | Fine adjustment |

Shift and Ctrl have no effect while surface snap is placing an object.

## What can't be edited

* Building blocks, such as walls and foundations, which don't update for players while the server is running
* Dropped items, item bags and corpses
* Players

## Configuration

```json
{
  "Selection range (metres)": 20.0,
  "Surface snap on by default": true,
  "Surface snap range (metres)": 30.0,
  "Move snap step (metres)": 0.1,
  "Rotation snap step (degrees)": 5.0,
  "Scale snap step": 0.1,
  "Fine adjust factor (Ctrl)": 0.2,
  "Hold to reset (seconds)": 0.75,
  "Smallest scale": 0.001,
  "Largest scale": 10.0,
  "Most handle redraws per second (5 to 30)": 30.0,
  "Seconds between duplicates": 1.0,
  "Menu background blur material (asset path)": "assets/content/ui/uibackgroundblur.mat"
}
```

The redraw rate also drops by itself when the server's frame rate falls or drawing gets expensive.

## Localization

All chat, menu and panel text can be translated. The English file is created on first load as `TinkerTool.json` in the `lang/en` folder.

## Good to know

* There is no undo. Deleting is permanent.
* Position reset returns an object to where it was before the tool first moved it, until the plugin reloads.
* Duplicates copy the object type, skin, rotation and scale, but not contents, locks or wiring.
* Very small objects are hard to aim at, so they can be hard to select again.

## Development

The plugin is a single file, `src/TinkerTool.cs`. Building the project with `dotnet build` expects a Carbon server in `Rust/server`, and copies the plugin into its plugins folder. The [Carbon quickstart](https://github.com/CarbonCommunity/Carbon.QuickStart) sets one up.

## License

MIT, see `LICENSE`.
