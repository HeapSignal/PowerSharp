# Camera feed decks

| Corpus deck | Content | Made with |
|---|---|---|
| `team-authored/powerpoint-media-cameo` | A layout with a placeholder for the camera, and a slide of that layout with the placeholder empty. No camera was used | PowerPoint 16.0 build 20729 (Microsoft 365), `New-MediaDecks.ps1` |

What PowerPoint wrote in that deck:

- The placeholder is `p:ph[@type="media"]` with the extension `{56F484CC-4922-43CF-B6FB-B326C6A72FC8}`, which holds `p232:phTypeExt/p232:type/p232:cameo`. [MS-PPTX] section 2.22 publishes the element and not the URI.
- An empty placeholder on a slide is a `p:sp`, so it is a placeholder and no camera feed for PowerSharp.

Still wanted: a slide with a camera feed from the Camera button, and the placeholder with a camera in it. They decide whether other markup marks a camera feed (`liveFeedProps` of [MS-ODRAWXML] section 2.42). Both need a camera, so a person must make them, with the lens covered.
