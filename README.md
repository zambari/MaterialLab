# MaterialLab

*Tired of opening Photoshop just to tweak levels on a texture? Or missing out on PBR because downloaded metallic/roughness maps need to land in an alpha channel for Unity — another round-trip in an external editor? Or sitting on piles of textures with no patience to wire them into materials? MaterialLab is an editor-only toolkit that lets you edit texture assets in place, combine PBR maps, and one-click materials from selected textures — without leaving Unity.*




## Material creation

Material creation follows the active render pipeline: Standard for Built-in projects and URP/Lit for URP projects. MaterialLab recognizes both `_MainTex` and URP's `_BaseMap` base-texture conventions.

![Material creation](Docs-Images/materiallab-material-cration.png)

One-button material creation: select your textures, see roles inferred from filenames, hit **Create new material**. The tool creates a `.mat` next to your primary texture, assigns Main, Metallic, Normal, Height, Occlusion, Emission as the shader supports, and selects the new asset. If you have hundreds of textures and want to try combinations, this can save hours. I’ve been through those hours; this tool is what I brought back from the trip.


---
## Editing textures  (curve + levels + invert + histogram)


With MaterialLab you can edit texture assets in place without leaving Unity. Levels, curves, and histogram feedback live in the Texture Edit tab; no external editor required.



![Material Lab: Realtime preview](Docs-Images/materiallab-preview-long.gif)


Layout: source preview | controls (sliders, invert, curve) + histogram | result preview.

 Histogram is built from a low-res proxy so feedback is fast; it updates as you tweak. After “Save in place” or “Save with backup,” the panel keeps using an in-memory copy of the pre-save pixels so your meticulously dialed in curve/slider sweet-spot will still be relevant for tweaks - until you change the selection. 

 Surprisingly quite a wide range of transformations can be achieved with only levels/curves/invert/flip. Back when I was spending time as an After Effects operator, levels and curves combo was often the first (and sometimes the last) effect added to most layers. I used to be obsessed about curves, tested every plugin I could to be better than AE's built in curves. I can highly recommend [Fresh Curves](https://frischluft.com/curves/) if you wanted my recommendation. 

![Material Lab: Curves](Docs-Images/materiallab-curves.gif)

 Curve editor in Unity has not been designed specifically for that, but does the job well.
 
  If you find yourself dialing the perfect curve (if you want to use Curves, you can reset and ignore gain and offset controls - all possible outcomes, including invert and a lot more can be set up using Curves alone).
  
  So anyways, when you dive in - remember to lock the selection using the toggle at the top of the window to avoid loosing your curve settings. The settings live in memory only, and will reset if you click on another texture. 
  
  If you want to do anything more serious than levels, curves, invert or flip - you are probably still going to use Gimp or a more sophisticated tool. 



## Texture Combiner ##  

- **Texture Combiner** — Metallic + roughness/smoothness → one Unity-style combined map (metallic RGB, smoothness alpha). Select 2–3 textures; roles are inferred; optional timestamp on output, save as new.

The combiner only *creates* maps. It has a single save button — **Combine as new** — and never overwrites a source texture. Once the packed map exists, tweaking it is the Metallic Edit tab's job.

![Material creation](Docs-Images/materiallab-combiner.gif)


## Metallic Edit ##

Takes an **existing** packed metallic/gloss map and lets you tune it against the actual mesh before writing anything.

**Valid input** — any one of:
- a metallic/gloss texture asset selected in the Project window,
- a material with a metallic map,
- a GameObject whose renderer uses such a material.

When more than one is reachable from the selection (a renderer with several materials, say), a **Source** dropdown picks which map to edit.

**Begin live edit** splits the map into its two editable halves — metallic from RGB, smoothness from alpha — each with the usual multiplier/offset/invert/curve controls and histogram. The recombined result is pushed onto the live target continuously, at the reduced preview resolution the adjust controls already work at, on a ~120 ms timer rather than per slider tick. **Push full resolution** processes the real thing once so you can check the result before committing.

**Nothing is written to disk until you commit.** How the preview reaches the target depends on what you selected:

| Target | Mechanism | Can it leak into an asset? |
| --- | --- | --- |
| Renderer | `MaterialPropertyBlock` override on that renderer only | No — property blocks are never serialised into the scene |
| Material | the shared material's slot is set in memory; the material is *not* marked dirty | No — and the preview is dropped before any asset save regardless |
| Texture asset alone | preview shown in the window only | No live target to affect |

The preview is also dropped automatically on script recompile, entering play mode, scene save and asset save, and reverted when you change selection or leave the tab. Use the **selection lock** toggle to keep an edit alive while clicking around.

**Commit** writes a timestamped copy next to the source (**Save as new**, tracked by Undo File Creation) or overwrites the source (**Save in place**). For material and renderer targets, **Re-point material to the new map** then swaps the material's metallic slot over to the saved asset — that step is the only one that records undo and dirties anything. **Split to two textures** writes the two edited channels out as separate `_metallic` / `_smoothness` assets instead.

### Duplicate material for this renderer (A/B)

Re-pointing edits the material *everything* using it shares. For renderer targets, **Duplicate material for this renderer** copies the material to `<Name>_variant_<timestamp>.mat` and assigns the copy to that renderer slot only. Commit then lands on the copy and the original material is left exactly as it was.

Available both before you start and mid-edit — the copy is property-for-property identical, so an in-progress edit survives the switch with your sliders intact. Once a variant exists the section turns into **Show original / Show variant**, which swaps the renderer between the two. Swapping ends the current edit and turns the live preview off, so what you're comparing is the two materials rather than a preview sitting on top of both.

The variant `.mat` is tracked by **Undo File Creation**, which puts the original material back on the renderer before deleting it.


## Material tab (detail)

**From selected textures:** Builds TextureAssetMatcher from selection, shows a grid of role labels + texture previews, name field, **Create new material**. **From selected material:** Same grid fed from the material’s shader properties — inspect which textures the material uses. If both textures and a material are selected, both sections appear. Clicking a slot in the grid pings that texture in the Project window.

---

 **Role assignment from filenames** — TextureAssetMatcher infers PBR roles (Main, Albedo, Metallic, Roughness, Smoothness, Normal, Height, Occlusion, Emission) from texture names. Select a set of exported textures and the UI shows which role each got; heuristics avoid false hits. Same logic drives the Combiner and the Material tab. This way if you want to quickly build a lot of materials from multiple textures, you simply select desired texture set in the project window, and as long as parts of the filename suggest a role/purpose of this texture, you can press Create and have a new material created with a single click

![Material creation](Docs-Images/materiallab-material-creation.gif)

## Texture Edit (flip)

Single-texture operations: choose a texture, use **Locate** to ping it in the Project window, pick an operation (flip, rotate, invert, etc.). Result is saved as a **new asset** next to the original. **Edit** reveals TextureAdjustElement: multiplier/offset sliders, invert, curve editor, histogram, Reset. Timestamp/naming is shared with the Combiner (“Save as new”, “Add timestamp”).


---

## Other features at a glance

- **Tabbed window** — Texture Edit, Texture Combiner, Metallic Edit, Material, Blender. Each texture/material tab tracks selection independently.
- **Blender versions** — The Blender tab lists detected installations, lets you choose which one **Push To Blender** opens, and provides a per-version button for updating the FBX round-trip tools script.
- **Selection lock** — Each tab has a selection-lock toggle (in the base tab). When locked, all `SelectionChanged` callbacks are ignored, so you can use Unity’s selection for something else (e.g. inspecting another asset) without the tab switching context.
- **Alpha preview** — TexturePreviewElement can show color, alpha, or alpha-normalized with min/max; checkerboard icon in the corner cycles modes. Handy for placing smoothness in alpha.
- **Make readable** — If a texture isn’t readable, a **Fix** button appears; enabling Read/Write and reimport is explicit, not automatic.

---

## What each save button does (and why it matters)

**Before you touch anything:** Destructive edits overwrite files. Prefer “Save as new” or “Save with backup” until you’re sure. If you don’t use version control, one bad slider session can overwrite originals with no way back.

- **Save in place** — Overwrites the current asset. Fast, immediate results (all materials using this texture are affected immediately) destructive. It is recommended to create a physical copy of the texture asset in the project window using (ctrl+D/cmd+D). Only use when you know the asset is versioned or disposable.
- **Save as new** — Writes a new file with a timestamp suffix; the new asset is tracked so **Undo File Creation** can remove it and restore selection. Safe default for “I want to keep the original.”. This creates a fresh asset that is not initially linked to anything.
- **Save with backup** — Best of both worlds - copies the original to `*_backup_<timestamp>`, then overwrites the original. Lets you keep tweaking and re-saving; the editor keeps an in-memory snapshot of the pre-save texture so your sliders/curves still apply to what you had until you change selection.

Save buttons only appear after you change something (multiplier, offset, invert, curve). **Reset** restores controls to defaults without saving.

Not every tab offers all three. The **Texture Combiner** only ever creates files, so it shows **Combine as new** alone. **Metallic Edit** offers save-as-new and save-in-place, since re-pointing the material makes a new asset just as usable as an overwrite.

---

## Safety

Operations that overwrite originals are explicit (Save in place, Save with backup). Default bias is **new assets** — “Save as new” and “Save with backup” are the safe options. If you move sliders and destructively save without version control, you can overwrite originals with no undo. If you’re still not using Git in 2025, may the AI have mercy on you.


