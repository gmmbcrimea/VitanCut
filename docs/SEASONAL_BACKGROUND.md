# Seasonal Background

`season` selects the local calendar season (northern hemisphere): winter December–February, spring March–May, summer June–August, autumn September–November. A running scene checks month changes without a restart. Spring uses a painted meadow with a moving feathered mask sampling displaced pixels from the same texture, summer warm specks, autumn falling leaves. Winter has snowy 2D ground, footsteps, a swaying garland and snowfall.

All motion uses the main-window background clock, including its one-second acceleration/deceleration. The scene remains behind normal UI; only the narrow accumulated snow caps are drawn on visible buttons and the upper and lower edges of panels, in a non-hit-testable layer. Opaque sections hide the ordinary background. No seasonal layer is added to child windows. Acrylic, reduced-motion and application animation settings remain authoritative.

Winter uses 360 reusable snow particles, 20 bulbs and three staggered walkers. Curved paths leave the viewport. Each tread appears over 0.25 seconds, lasts ten strides and fades over the last stride at the individual walking pace. Each walker takes at most one step per 0.58 seconds; expired boot shapes are reused. Snow accumulates up to 5 logical pixels high, tapering to zero at both ends with a shaded base. Ledges are checked against ancestor visibility, scroll viewports and button hit testing. Hidden surfaces lose their snow. Scene contents are reset on changing season/mode, not saved in the database.

Season omits the ambient accent gradient. Winter uses white and spring uses green main-window accents and temporarily disables accent selection; the stored preference and child-window palette are unchanged.

## Generated Assets

`native-winui/Assets/season-grass.png` is an original generated top-down gouache meadow. Wind animates a 384 x 224 patch of the same decoded painting. The development build with `VITANCUT_SEASON_PREVIEW` supports F5/F6 for previous/next season without saving an override.

`native-winui/Assets/season-snow.png` was generated with the built-in image generation tool and copied into the repository. The earlier photographic forest draft is not used.

Final prompt:

> A background texture for a polished cozy 2D game, wide 16:9 canvas, straight top-down orthographic view of ground already completely covered in thick snow. Entire canvas is snow surface, no horizon, no sky, no trees, no landscape, no buildings, no objects, no people. Soft layered rounded snowdrifts with subtle sculpted ridges and shallow depressions, broad mostly smooth central snow field, lightly powdery white snow texture, gentle icy pale blue shading defining the low snow mounds around the edges. Hand-painted 2D game environment art, clean restrained shapes, soft edges slightly defocused, no outlines, no text, no interface, no bokeh, no orbs. This is snowy ground seen from above, not a winter landscape and not falling snow. Keep contrast low enough to sit underneath a desktop application's translucent interface.

## Verification

Core checks cover calendar boundaries and preference recognition. `VITANCUT_BACKGROUND_CHECKS` exercises actual WinUI selection, pause/resume, winter footprint bounds, flake deposition, preferences after reload, and a RenderTargetBitmap screenshot. It uses isolated development data.
