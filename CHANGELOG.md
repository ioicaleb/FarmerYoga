# Changelog

## 1.3.1

- **Hidden clothing is fully hidden.** Details painted in normal colors, like buttons and belts, no longer stay
  behind when a pack hides a shirt or pants.
- **Clothing shades come from one color.** Marker art uses shades of the main color of the player's shirt or
  pants, so a second color no longer shows up as a stripe in the shading.
- **`fy_check` no longer warns about HD sheets sized in the event command.** It notes that it can't check their poses.
- **`fy_check` no longer reports a registered sheet's body image as a second sheet with missing clothing.**
- **Hair fits the body you choose.** With "Body for custom poses" set to a body unlike your farmer's, hair no longer
  sits one pixel too high or low.
- **New API for other mods:** `IsPosing` tells them when a farmer is using a custom sheet.

## 1.3.0

### For players
- **New option: Body for custom poses.** Choose whether events use art matching your farmer, a masculine
  body, a feminine body, or a neutral body when a pack provides one.
- **New option: Allow mods to hide clothing.** Turn it off and events always draw the pack's clothing art.
- **Your outfit carries into poses.** Packs can paint clothing that recolors to whatever you're wearing, and
  HD poses can match your skin and hair color.
- **Safer events.** If a pack's sheet is missing or broken, your farmer returns to normal and stands still
  instead of showing the wrong art, and the event keeps going.
- **Split-screen fix.** One player's event no longer changes the other player's farmer.
- **No more writes to other mods' folders.** FarmerYoga only reads content packs.

### For content pack creators
- **HD sprites.** Use poses of any size, like 64x132, and switch between as many sheets as you need.
- **Registered sheets.** Declare a sheet once in `Mods/ioicaleb.farmeryoga/Sheets`, with any file names,
  then use `changeFarmerSprite {{ModId}}_Name` in events.
- **Clothing, skin, and hair markers.** Paint reserved colors and FarmerYoga swaps in the player's own.
- **Hide clothing** with `hide shirt|pants|both`, or `Hide` on a registered sheet.
- **Hair rules.** Hide the hair or turn it to face another direction on specific frames.
- **Neutral bodies.** Add an optional `BodyNeutral`, or `farmer_neutral_<suffix>` for older packs.
- **`fy_check`** finds missing images, bad sizes, and mismatched pose counts before you release.
- **`fy_export` and `fy_clear`** manage offset edits, which are now saved outside your pack folder.
- **Shared events.** Events played for several players at once show your poses on that event's farmer.

Older packs keep working without changes. Set `MinimumVersion` to `1.3.0` to use the new features.
