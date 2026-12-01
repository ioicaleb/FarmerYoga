# Free Yoga for Farmers

Free Yoga for Farmers lets an event temporarily swap the farmer's sprite sheet — body, shirt, and pants — for a
fully custom one, so events can show poses and actions the base game's animation set can't. It's
built to be driven entirely by **content packs**: Free Yoga for Farmers itself ships no art or events, it's a
framework other mods hook into.

This document is for anyone building a content pack that uses Free Yoga for Farmers.

---

## Requirements

Your content pack needs two dependencies in its `manifest.json`:

- **Content Patcher** — used to load your PNGs and add your event to the game (`Load`/`EditData`).
- **FarmerYoga** (unique ID `ioicaleb.farmeryoga`) — used to trigger the sprite swap from your event.

Set `MinimumVersion` so SMAPI tells players to update instead of your event breaking:

```json
  "Dependencies": [
    { "UniqueID": "Pathoschild.ContentPatcher" },
    { "UniqueID": "ioicaleb.farmeryoga", "MinimumVersion": "1.3.0" }
  ]
```

## Registering sheets (recommended)

**New in 1.3.** Declare each sheet once, then use its ID in any event. Your images can have any file name.

```json
{
  "Format": "2.0.0",
  "Changes": [
    { "Action": "Load", "Target": "Mods/{{ModId}}/SitBody", "FromFile": "assets/sit_body.png" },
    { "Action": "Load", "Target": "Mods/{{ModId}}/SitBodyFemale", "FromFile": "assets/sit_body_female.png" },
    { "Action": "Load", "Target": "Mods/{{ModId}}/SitPants", "FromFile": "assets/sit_pants.png" },
    { "Action": "Load", "Target": "Mods/{{ModId}}/SitShirt", "FromFile": "assets/sit_shirt.png" },
    {
      "Action": "EditData",
      "Target": "Mods/ioicaleb.farmeryoga/Sheets",
      "Entries": {
        "{{ModId}}_Sit": {
          "Body": "Mods/{{ModId}}/SitBody",
          "BodyFemale": "Mods/{{ModId}}/SitBodyFemale",
          "Pants": "Mods/{{ModId}}/SitPants",
          "Shirt": "Mods/{{ModId}}/SitShirt",
          "Size": "64x132"
        }
      }
    }
  ]
}
```

```text
changeFarmerSprite {{ModId}}_Sit/showFrame 4/pause 800/changeFarmerSprite base
```

| Field | Default | What it does |
| --- | --- | --- |
| `Body` | Another body | Masculine body art |
| `BodyFemale` | Another body | Feminine body art |
| `BodyNeutral` | None | Optional neutral body art. See [Choosing a body](#choosing-a-body) |
| `Shirt` | None | Shirt art |
| `Pants` | None | Pants art |
| `Size` | `16x32` | Pixel size of one pose |
| `ShirtSize` | `8x8`, or `Size` for HD | Pixel size of one shirt cell |
| `Hide` | `none` | `shirt`, `pants`, `both`, or `none` |
| `Offsets` | None | Hair and accessory offsets by frame, like `{ "4": [1, -2] }` |
| `Hair` | None | Hide hair or turn it per frame, like `{ "4": "hide", "9": "up" }`. See [Hair rules](#hair-rules-for-each-frame) |

Always include `{{ModId}}` in the ID, so your sheet can't collide with another pack. A size or `hide` on
the command overrides the sheet's value for that swap.

### Choosing a body

**New in 1.3.** Players choose which body your poses use with the "Body for custom poses" option:
match their farmer, masculine, feminine, or neutral. A body you don't provide falls back to the farmer's
usual one, then to any body you do provide, so a pack with a single body works for everyone.

You only need to provide the bodies you want to support. `BodyNeutral` is optional. If your pack has
only one body, set it as `Body` and every farmer will use it.

### Before you release

Run `fy_check` in the SMAPI console. It reports missing images, sizes that don't divide evenly, mismatched
pose counts, and hidden clothing with no art to fall back on.

If a sheet can't load, the farmer returns to normal and stands still until the next valid swap. If a frame
doesn't exist, the farmer holds the last valid pose. Both log a warning, so they're easy to catch in testing.

For an HD sheet that only gives its size in the event command, `fy_check` can't count the poses and says so.
Register the sheet to have them checked.

## File naming (older packs)

Packs that use this naming keep working, but new packs should register their sheets instead.

A minimal content pack looks like this:

```
YourPack/
├── manifest.json
├── content.json
├── FY_Offsets.json← optional, created with fy_export
└── <subfolder> (If you want to organize them into subfolders)/
    ├── farmer_<suffix>.png
    ├── farmer_girl_<suffix>.png
    ├── farmer_neutral_<suffix>.png← optional, see Choosing a body
    ├── shirts_<suffix>.png
    └── pants_<suffix>.png
```

`<suffix>` is whatever short name you pick for this sprite set (e.g. `yoga1`). It's used consistently
across all four image names and in the event command that activates them.
`<subfolder>` is completely optional. You can store your images however you want.

### content.json

Use Content Patcher's `Load` action to register your images under the asset names Free Yoga for Farmers expects
(`Characters/Farmer/farmer_<suffix>`, `farmer_girl_<suffix>`, `shirts_<suffix>`, `pants_<suffix>`), and
`EditData` to add your event. For example:

```json
{
  "Format": "2.2.0",
  "Changes": [
    { "Action": "Load", "Target": "Characters/Farmer/farmer_<suffix>", "FromFile": "Images/farmer_<suffix>.png" },
    { "Action": "Load", "Target": "Characters/Farmer/farmer_girl_<suffix>", "FromFile": "Images/farmer_girl_<suffix>.png" },
    { "Action": "Load", "Target": "Characters/Farmer/shirts_<suffix>", "FromFile": "Images/shirts_<suffix>.png" },
    { "Action": "Load", "Target": "Characters/Farmer/pants_<suffix>", "FromFile": "Images/pants_<suffix>.png" },
    {
      "Action": "EditData",
      "Target": "Data/Events/Farmhouse",
      "Entries": {
        "yourEventKey": "none/5 5/farmer 5 7 2/skippable/changeFarmerSprite <suffix>/ ... your event ... /pause 1000/globalFade/pause 500/end"
      }
    }
  ]
}
```

You always need `shirts_`/`pants_` images for a given suffix, even
if the shirt or pants art is just fully transparent placeholder — Free Yoga for Farmers doesn't require them to
contain anything, but it does look for them at those asset names.

## Using it in an event

Two custom event commands are available anywhere in an event script:

- **`changeFarmerSprite <suffix>`** — switches the farmer to your custom sheet, hides their equipped
  shirt/pants for the duration, and swaps in your hair/accessory offsets for this suffix.
- **`changeFarmerSprite <suffix> <width> <height>`** — uses an HD sheet. See [HD sprites](#hd-sprites).
- **`changeFarmerSprite <suffix> hide shirt|pants|both|none`** — chooses which clothing to leave
  undrawn. See [Hiding clothing](#hiding-clothing). Size and `hide` can be combined.
- **`changeFarmerSprite base`** — reverts everything: texture, hair/accessory offsets, size, and
  hidden clothing.

The player's gear is never unequipped. Every option lasts only until the next `changeFarmerSprite`
or the end of the event, so switch between sheets as often as you like.

You don't strictly have to call `changeFarmerSprite base` yourself — it happens automatically the
moment the event ends (`Game1.eventUp` becomes false) — but calling it explicitly partway through an
event is fine if you want to switch back before the event finishes.

### Always fade before `end`

**End every custom-sprite event with a `globalFade` (and a short `pause` after it) before `end`.**
Event teardown briefly shows the farmer's real vanilla appearance for a frame as the game's own
cleanup runs, independent of anything Free Yoga for Farmers does — this is normal Stardew event behavior, not a
bug, and the standard fix community-wide is the same one you'd want anyway for a smooth transition:

```
.../pause 1000/globalFade/pause 500/end
```

Skipping this will show a brief, jarring flash of the farmer's normal clothes right at the end of the
event.

## Sprite sheet conventions

All sheets use a 16×32 pixel grid per pose for farmer's and pants and a 8x8 pixel grid for shirts by default, matching the base game's convention.

- **`farmer_<suffix>.png` / `farmer_girl_<suffix>.png`** — your custom body. Each row is 32px tall.
**Only the leftmost 6 columns of each row count as distinct poses** — this matches the vanilla
layout, where the remaining columns to the right of those 6 are arm and accessory sub-frames for
those same 6 poses, not additional poses. Your event's `animate`/frame commands should only ever
reference indices within that 6-per-row range.
- **`shirts_<suffix>.png`** — 8×8 cells. Doesn't need to match the body sheet's dimensions — only its
own internal frame count/order needs to line up pose-for-pose with the body (frame *N* here should
be the same pose as frame *N* in the body sheet).
- **`pants_<suffix>.png`** — 16×32 cells, same pose-for-pose correspondence as shirts.
- All three are read left-to-right, top-to-bottom, wrapping to a new row automatically based on each
file's own width — you don't need to pad a sheet out to some fixed size, just make sure it actually
contains a cell for every pose your event uses.
- Your body art is what shows wherever no clothing is drawn, so paint it complete underneath.
- **`NEW TO V1.2` Set custom sheet dimensions** You can now set custom dimensions for your farmer, pants, and shirt sheets. V1.2 adds adjustability to the frame    sizes. You can either edit the `FY_Offsets.json` file directly or use the SMAPI console command setDimensions command. Farmer and pants sheets use the same dimensions. This will default to the vanilla size if not changed.

```
  setDimensions <suffix> <pants cell width> <pants cell height> <shirt cell width> <shirt cell height>
```
- Width and height are in pixels. All 4 dimensions are required.
- A shirt cell wider than 8 pixels adds detail, not size. Since 1.3, it's scaled to the width of a normal shirt.
  In 1.2, it drew at full size and covered too much.
- Every `SheetID` (your `<suffix>`) must be unique across **every** loaded Free Yoga for Farmers content pack,
  not just your own — if two packs register the same suffix, only one will be used, and the console
  will log a warning telling you which pack won.
- setDimensions will write to your config file so that sheet will always size to the correct dimensions and revert back for any other sheet.

## HD sprites

**New in 1.3.** Pass your cell size to use a high-resolution sheet:

```
changeFarmerSprite yoga1 64 132
```

- **Each pose is one complete image.** The game's body, arms, hair, hat, and accessories aren't drawn
  during an HD pose, so include hair in your art if you want it visible.
- **The frame number is the cell number**, read left to right and top to bottom using your sheet's own
  width. `showFrame 12` draws cell 12.
- **Size comes from width.** A 64-wide cell is 4x, so it draws at the normal farmer width.
- **Art is aligned at the feet.** Extra height extends upward, so a 64×132 cell has 4 pixels of headroom
  above a normal 4x farmer.
- **Shirt and pants sheets use the same cell size as the body**, with the same poses in the same order.
- **Don't register these sheets with Scale Up.** Free Yoga for Farmers already scales them, and doing both
  would scale them twice.

To switch between several HD sheets in one event, call the command again:

```
changeFarmerSprite sit1 64 132/showFrame 4/pause 800/changeFarmerSprite stretch2 64 132/showFrame 10/pause 800
```

## Matching the player's clothes

**New in 1.3.** Paint clothing with these reserved colors in your `shirts_<suffix>` and `pants_<suffix>`
sheets. In game, they're replaced with the colors of whatever the player is wearing.

| Part | Light | Mid | Dark |
| --- | --- | --- | --- |
| Shirt | `#FF00FF` | `#CC00CC` | `#990099` |
| Sleeves | `#00FFFF` | `#00CCCC` | `#009999` |
| Pants | `#00FF00` | `#00CC00` | `#009900` |

- **Use light, mid, and dark for shading.** They map to three shades of the garment's main color, sorted by brightness.
- **Paint sleeves separately from the shirt.** On sleeveless shirts, sleeve markers become the player's skin tone.
- **Colors carry over, but patterns don't.** Stripes, logos, and second colors are left out.
- **You can mix markers and normal art.** Pixels that aren't marker colors, like buttons or belts, stay as painted.
- **Soft edges work,** as long as the color is still the exact marker with partial transparency.
- **Prismatic clothing** uses its color from when the pose is first shown.

Sheets without marker colors work exactly as they did before 1.3.

### Matching skin and hair on HD poses

HD poses replace the game's body and hair, so paint these colors on your **body** sheet to match each
player's farmer. Hair color adapts, but the hairstyle is whatever you paint. The dark skin color is the game's skin *outline*
color, which can be plum or another strong color, so use it for outlines instead of shading.

| Part | Light | Mid | Dark |
| --- | --- | --- | --- |
| Skin | `#FFFF00` | `#CCCC00` | `#999900` |
| Hair | `#FF8000` | `#CC6600` | `#994D00` |

## Hiding clothing

**New in 1.3.** Add `hide` to leave clothing undrawn for that sprite:

```
changeFarmerSprite yoga1 hide shirt
changeFarmerSprite yoga1 hide pants
changeFarmerSprite yoga1 64 132 hide both
```

- Hiding a garment hides its whole sheet, including details painted in normal colors, like buttons and belts.
  Markers for the other garment stay.
- Standard-size sheets with no shirt art still draw the player's sleeves on the arms. Add `hide shirt` if your
  body art is bare, so the arms use the player's skin tone. `fy_check` warns about a registered sheet that hides
  a shirt with no shirt art, because players who turn off hidden clothing will see the body art and sleeves.
- Hiding a shirt also hides sleeve markers, and arms on standard-size sprites use the player's skin tone.
- The player's items stay equipped and return to view when the event ends.
- The next `changeFarmerSprite` resets this, so repeat `hide` on each sheet that needs it, or set `Hide` on a registered sheet.
- **Players can turn this off** with the "Allow mods to hide clothing" option. Your shirt and pants art then
  draws normally, so always paint complete clothing on those sheets, even for poses that hide it.
- If your pack includes adult content, follow the Nexus Mods content rules and tag it accordingly.

## Hair and accessory offsets (`FY_Offsets.json`)

Since your custom poses don't match the vanilla animation set, hair and accessories need their own
per-frame position offsets or they'll draw in the wrong place relative to your custom body.

Every pose starts at `[0, 0]`. Use the in-game SMAPI console (not an event command) to dial them in:

```
setFrameOffset <sheet> <frame-index> <x-offset> <y-offset>
getFrameOffset <sheet> <frame-index>
fy_export <sheet>
fy_clear <sheet>
```

- `frame-index` is the pose index within the 6-per-row body scheme described above (0-based).
- Offsets are in pixels; positive X is right, positive Y is down.
- Your edits persist between sessions on your machine, and FarmerYoga never writes to a pack's folder.
- When you're done, `fy_export` writes a file and tells you where it is. Copy it into your pack, or paste
  its `Offsets` into a registered sheet, then run `fy_clear` to discard your local copy.

## Hair rules for each frame

**New in 1.3.** Offsets nudge hair into place, but some poses need more. Add `Hair` to a registered sheet
to change how the game draws hair and accessories on specific frames:

```json
"Hair": { "4": "hide", "9": "up", "10": "left" }
```

| Value | What it does |
| --- | --- |
| `hide` | Doesn't draw the farmer's hair or accessories. Paint them into your body art if you want them |
| `up`, `down`, `left`, `right` | Draws the hair as if the farmer faced that way, like the back of the head for a pose facing away |

- Rules apply to standard-size poses in single player. HD poses never draw the game's hair, and
  multiplayer poses don't either (see [Multiplayer](#multiplayer)).
- Hats aren't drawn during standard-size poses, so a hat can never sit on the wrong head.
- `fy_check` warns about rules for frames your body sheet doesn't have.

## Multiplayer

- **Each screen is separate.** In split-screen co-op, one player's event only changes their own farmer.
- **Other players see the normal farmer.** Stardew doesn't send event animations to other players, so they
  see the farmer standing or walking, not the poses. Custom art is never sent to them, so they don't need
  your pack.
- **Shared events show the poses.** When an event plays for several players at once, each player with your
  pack installed sees the custom poses on that event's farmer.
- **Paint hair and accessories into standard-size poses for multiplayer.** In multiplayer, FarmerYoga draws
  these poses itself, so the game's hair, accessories, and offsets aren't used.

## Known limitations

- On older-style sheets, shirt or pants art with fewer poses than the body wraps around to reuse earlier
  frames. Registered and HD sheets draw nothing for a missing clothing pose instead. Run `fy_check` to
  catch both.
- When a player picks a body that differs from their farmer's, the game's blinking eyelids can sit one pixel
  off on standard-size side poses.

## Roadmap

- Showing poses to other players during an event that only one player is watching. This needs changes to how
  Stardew shares events, so it isn't planned unless the game adds support.
