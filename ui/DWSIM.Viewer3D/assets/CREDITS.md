# Assets of DWSIM 3D

Every asset here, except the icons, is under the Creative Commons CC0 1.0 Universal licence (public domain dedication).
CC0 asks for no credit; the sources are listed so they can be found again.

## Ground textures (ambientCG, CC0 1.0)

Colour, normal (OpenGL) and roughness maps, scaled down to 512 x 512.

| File | Source |
|---|---|
| `textures/concrete_*.jpg` | Concrete 034, https://ambientcg.com/view?id=Concrete034 |
| `textures/gravel_*.jpg` | Gravel 022, https://ambientcg.com/view?id=Gravel022 |
| `textures/grass_*.jpg` | Grass 004, https://ambientcg.com/view?id=Grass004 |

## Material and fence textures (ambientCG, CC0 1.0)

Scaled down to 512 x 512. The equipment keeps its own colours; these maps add the surface detail.

| File | Source |
|---|---|
| `textures/painted_normal.jpg`, `painted_roughness.jpg` | Painted Metal 004, https://ambientcg.com/view?id=PaintedMetal004 |
| `textures/metal_normal.jpg`, `metal_roughness.jpg` | Metal 032, https://ambientcg.com/view?id=Metal032 |
| `textures/cladding_normal.jpg` | Corrugated Steel 005, https://ambientcg.com/view?id=CorrugatedSteel005 |
| `textures/fence_albedo.png` (colour with the opacity in alpha), `fence_normal.jpg` | Fence 006, https://ambientcg.com/view?id=Fence006 |

## Models

| Folder | Source and licence |
|---|---|
| `models/kenney/vehicles` | Car Kit 3.1 by Kenney (www.kenney.nl), CC0; licence text in the folder |
| `models/kenney/people` | Mini Characters 2.0 by Kenney (www.kenney.nl), CC0; licence text in the folder |
| `models/kenney/industrial` | City Kit (Industrial) by Kenney (www.kenney.nl), CC0: seven buildings, water tower, solar panel group, windmill, three shipping containers; licence text in the folder |
| `models/kenney/commercial` | City Kit (Commercial) by Kenney (www.kenney.nl), CC0: three buildings and two parasols; licence text in the folder |
| `models/kenney/roads` | City Kit (Roads) by Kenney (www.kenney.nl), CC0: electricity pole and dumpster; licence text in the folder |
| `models/kenney/nature` | Nature Kit by Kenney (www.kenney.nl), CC0: trees (also dark and autumn), small trees, pines, palms, bushes, flowers, stones, rocks and tall rocks; the window shades their leaves, grass and bark in natural tones, and the earth of the rocks in stone grey; licence text in the folder |
| `models/polyhaven/*` | Poly Haven (https://polyhaven.com), CC0: Barrel 01, Fire Hydrant, Korean Fire Extinguisher 01, Utility Box 01, Small LPG Tank, Wooden Crate 01, Concrete Road Barrier; glTF at 1K with the textures scaled down to 512 x 512 |

## Ambient sounds (OpenGameArt, CC0)

Mono Ogg Vorbis; the long recordings were cut to 60 s with a 2 s crossfade at the seam so they loop.

| File | Source |
|---|---|
| `sounds/birds_day.ogg` | "Park ambiences" by Thimras (park_ambience_birds.wav), https://opengameart.org/content/park-ambiences |
| `sounds/wind.ogg` | "Park ambiences" by Thimras (park_ambience_wind.wav), https://opengameart.org/content/park-ambiences |
| `sounds/crickets_night.ogg` | "Crickets ambient noise (loopable)" by Wolfgang_, https://opengameart.org/content/crickets-ambient-noise-loopable |
| `sounds/rain.ogg` | "Rain (loopable)" by Ylmir (1.ogg), https://opengameart.org/content/rain-loopable |
| `sounds/storm.ogg` | "Rain and thunders" by kindland (Dark_Rainy_Night), https://opengameart.org/content/rain-and-thunders |

## Realistic people, vehicles and trees (CC0)

| File | Source |
|---|---|
| `models/realistic/people/operator-a*`, `operator-b*` | Characters generated for DWSIM with Meshy (https://www.meshy.ai) on a paid plan, which gives their ownership to the maker; released under CC0. Rigged to the mannequin of the Universal Animation Library by `tools/rig_person.py`, with textures of 1024 x 1024 (2048 x 2048 in the `-hi` files); the masks and the `.json` measures are made by the same tool |
| `models/realistic/vehicles/*` | Fire truck, wheel loader, delivery van, service pickup, forklift and tanker truck generated for DWSIM with Meshy on a paid plan; released under CC0. Simplified from about 3 million triangles to 18 000 to 27 000 (80 000 to 113 000 in the `-hi` files) by `tools/simplify.gd` and brought to their real size by `tools/pack_model.py`, with textures of 1024 x 1024 (2048 x 2048 in the `-hi` files). The maker's emblems and the lettering of the tyres that the generator copied from real vehicles are painted out |
| `models/realistic/trees/*` | Eucalyptus, mango tree, yellow ipê and oiti generated for DWSIM with Meshy on a paid plan; released under CC0. The eucalyptus was simplified from 5.3 million to 82 000 triangles by `tools/simplify.gd` (its `-hi` file); every tree is drawn on crossed cards by `tools/tree_cards.py` (2 cards in the light file, 4 in the `-hi` file of the others, with their `_card.webp`) |
| `models/realistic/pets/luna*` | Luna, a Yorkshire terrier, generated for DWSIM with Meshy on a paid plan from a photo of the maker's dog; released under CC0. Rigged to the Shiba Inu of the Quaternius Ultimate Animated Animal Pack by `tools/rig_animal.py` |
| `models/realistic/pets/cat*` | "Rigged and animated Cat" by JonasDichelle, Blend Swap #86110, https://www.blendswap.com/blends/view/86110, licensed under CC-BY 3.0 (https://creativecommons.org/licenses/by/3.0/). Modified: exported to glTF by `tools/cat_export.py` (particle fur left out, materials converted, an idle animation added) and finished by `tools/cat_gear.py` (JPEG textures, scale) |
| `models/realistic/pets/doghouse*`, `models/realistic/pets/cathouse*` | A wooden doghouse and a cat house generated for DWSIM with Meshy on a paid plan; released under CC0. Reduced by `tools/simplify.gd` and `tools/pack_model.py` |
| `models/realistic/plants/*` | A grass clump and a dense shrub generated for DWSIM with Meshy on a paid plan; released under CC0. Drawn on crossed cards by `tools/tree_cards.py` (the shrub from pictures of its full model made by `tools/bake_cards.gd`) |
| `models/realistic/pets/shiba-animations.glb` | The Shiba Inu of the Ultimate Animated Animal Pack by Quaternius, CC0, https://quaternius.com/packs/ultimateanimatedanimals.html: the mascot, with its skeleton and its 12 animations, the glTF packed into a .glb, and a vest added by `tools/pet_gear.py` |
| `models/realistic/people/animations.glb` | Universal Animation Library (Standard) by Quaternius, CC0, https://quaternius.com/packs/universalanimationlibrary.html: 12 of its animations on its mannequin skeleton, kept by `tools/ual_animations.py` |

## Icons (Tabler Icons, MIT)

The icons of the bars, `icons/*.svg`, are Tabler Icons 3.41.1 (outline), https://tabler.io/icons, under the MIT License (`licenses/TABLER-ICONS-LICENSE.txt`). Their stroke is white, so that the buttons tint them.
