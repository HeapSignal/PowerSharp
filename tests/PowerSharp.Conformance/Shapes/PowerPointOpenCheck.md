# Rewritten corpus decks in PowerPoint

Checks that PowerPoint opens the decks of the corpus without a repair after PowerSharp has written every part of them from the model (T09.18.04, SR-SHP-082). The whole acceptance run has its own page,
[powerpoint-acceptance.md](../../../docs/testing/manual/powerpoint-acceptance.md); this one has a result for each file.

## Procedure

1. Write the decks into a folder outside of git. The files `*.rewritten.pptx` are the ones of this page, saved with `PptxSaveOptions.ForceRewrite`:

   ```bash
   dotnet run tools/PowerPointCheck/PowerPointCheck.cs -- --out <folder>
   ```

2. Validate each file (`powersharp validate <file>`). A file with an error does not go to PowerPoint.
3. Open each file in PowerPoint, one at a time. "Opened" means that it opened with all of its slides and that PowerPoint asked nothing: a question about a repair would have stopped the run.
4. Save it again as PPTX, and compare the numbers of slides, layouts, masters, shapes, characters, animations, transitions, charts, diagrams, media, embedded objects, comments, notes pages, ink parts and fonts with those of the file that went in.
5. Record the run here. Never commit the files: PowerPoint writes the name of the account into them.

## Run of 2026-12-29

PowerPoint for macOS 16.118.1 (build 16.118.26121929) on macOS 27.3.1. Decks of the main branch of 2026-12-29. A script opened them. 120 of 120 opened without a question, and no deck was refused. PowerPoint for Windows was not used: on 2026-12-29 the owner decided that this task counts with macOS.
There was no damaged control file, because a repair question stops PowerPoint for macOS until a person answers it.
The first deck, `animations-chart-builds`, took more than a minute to open, on a busy computer; it was opened a second time and took 9 seconds.

| Deck | Slides | PowerPoint | After PowerPoint had saved it |
|---|---|---|---|
| `team-authored/animations-chart-builds` | 5 | Opened | The same |
| `team-authored/animations-effects` | 17 | Opened | The same |
| `team-authored/animations-emphasis` | 29 | Opened | The same |
| `team-authored/animations-emphasis-options` | 12 | Opened | The same |
| `team-authored/animations-media-verbs` | 5 | Opened | The same |
| `team-authored/animations-paragraphs` | 6 | Opened | The same |
| `team-authored/animations-paths` | 18 | Opened | The same |
| `team-authored/animations-playback` | 38 | Opened | The same |
| `team-authored/animations-repeats` | 9 | Opened | The same |
| `team-authored/animations-sequences` | 7 | Opened | The same |
| `team-authored/animations-structures` | 4 | Opened | The same |
| `team-authored/artistic-effect-picture` | 1 | Opened | The same |
| `team-authored/chart-extensions` | 16 | Opened | The same |
| `team-authored/chart-view-defaults-pie-labels-3` | 21 | Opened | The same |
| `team-authored/chartex-boxwhisker` | 1 | Opened | The same |
| `team-authored/chartex-funnel` | 1 | Opened | The same |
| `team-authored/chartex-hier-three` | 1 | Opened | The same |
| `team-authored/chartex-hier-two` | 1 | Opened | The same |
| `team-authored/chartex-histogram` | 1 | Opened | The same |
| `team-authored/chartex-pareto` | 1 | Opened | The same |
| `team-authored/chartex-sunburst` | 1 | Opened | The same |
| `team-authored/chartex-treemap` | 1 | Opened | The same |
| `team-authored/chartex-waterfall` | 1 | Opened | The same |
| `team-authored/charts-bar-line-area` | 17 | Opened | The same |
| `team-authored/charts-pie-xy-stock-surface` | 19 | Opened | The same |
| `team-authored/charts-title-legend` | 23 | Opened | The same |
| `team-authored/charts-view3d` | 36 | Opened | The same |
| `team-authored/color-transforms` | 2 | Opened | The same |
| `team-authored/comments-legacy` | 1 | Opened | The same |
| `team-authored/comments-threaded-legacy` | 1 | Opened | The same |
| `team-authored/conformance-drawing-strict` | 2 | Opened | The same |
| `team-authored/conformance-drawing-transitional` | 2 | Opened | The same |
| `team-authored/conformance-guides-strict` | 1 | Opened | The same |
| `team-authored/conformance-guides-transitional` | 1 | Opened | The same |
| `team-authored/embedded-font-full` | 1 | Opened | The embedded font is gone |
| `team-authored/embedded-font-subset` | 1 | Opened | The embedded font is gone |
| `team-authored/extension-table-from-ppt` | 1 | Opened | The same |
| `team-authored/flatopc-basic-zip` | 2 | Opened | The same |
| `team-authored/frames-transitions-1` | 35 | Opened | The same |
| `team-authored/frames-transitions-2` | 35 | Opened | The same |
| `team-authored/header-footer-all` | 3 | Opened | The same |
| `team-authored/header-footer-no-title` | 3 | Opened | The same |
| `team-authored/header-footer-notes` | 3 | Opened | The same |
| `team-authored/header-footer-source` | 3 | Opened | The same |
| `team-authored/hyperlink-custom-show` | 2 | Opened | The same |
| `team-authored/hyperlink-end-show` | 2 | Opened | The same |
| `team-authored/hyperlink-first-slide` | 2 | Opened | The same |
| `team-authored/hyperlink-last-slide` | 2 | Opened | The same |
| `team-authored/hyperlink-last-viewed` | 2 | Opened | The same |
| `team-authored/hyperlink-next-slide` | 2 | Opened | The same |
| `team-authored/hyperlink-prev-slide` | 2 | Opened | The same |
| `team-authored/hyperlink-slide` | 2 | Opened | The same |
| `team-authored/layout-calibration` | 33 | Opened | The same |
| `team-authored/math-structures-1` | 10 | Opened | The same |
| `team-authored/math-structures-2` | 5 | Opened | The same |
| `team-authored/math-structures-3` | 5 | Opened | The same |
| `team-authored/model3d-views` | 1 | Opened | The same |
| `team-authored/morph-model3d` | 3 | Opened | The same |
| `team-authored/numbering-sequences` | 22 | Opened | The same |
| `team-authored/ole-embedded` | 1 | Opened | The same |
| `team-authored/placeholder-index-match` | 5 | Opened | The same |
| `team-authored/placeholder-master-without-body-footer` | 1 | Opened | The same |
| `team-authored/placeholder-notes-master-without-header-footer` | 1 | Opened | The same |
| `team-authored/placeholder-orphan` | 6 | Opened | The same |
| `team-authored/powerpoint-model3d` | 1 | Opened | The same |
| `team-authored/powersharp-captions-resaved` | 1 | Opened | The same |
| `team-authored/powersharp-model3d-resaved` | 1 | Opened | The same |
| `team-authored/ppt-animation-converted` | 20 | Opened | The same |
| `team-authored/ppt-browse-converted` | 3 | Opened | The same |
| `team-authored/ppt-review-converted` | 4 | Opened | The same |
| `team-authored/ppt-shape-custom-geometry-converted` | 22 | Opened | The same |
| `team-authored/ppt-shape-formats-converted` | 22 | Opened | The same |
| `team-authored/ppt-shape-types-converted` | 32 | Opened | The same |
| `team-authored/ppt-shape-word-art-converted` | 22 | Opened | The same |
| `team-authored/ppt-views-converted` | 2 | Opened | The same |
| `team-authored/properties` | 1 | Opened | The same |
| `team-authored/slide-size-a3` | 1 | Opened | The same |
| `team-authored/slide-size-a4` | 1 | Opened | The same |
| `team-authored/slide-size-b4iso` | 1 | Opened | The same |
| `team-authored/slide-size-b4jis` | 1 | Opened | The same |
| `team-authored/slide-size-b5iso` | 1 | Opened | The same |
| `team-authored/slide-size-b5jis` | 1 | Opened | The same |
| `team-authored/slide-size-banner` | 1 | Opened | The same |
| `team-authored/slide-size-hagakicard` | 1 | Opened | The same |
| `team-authored/slide-size-ledger` | 1 | Opened | The same |
| `team-authored/slide-size-letter` | 1 | Opened | The same |
| `team-authored/slide-size-overhead` | 1 | Opened | The same |
| `team-authored/slide-size-screen16x10` | 1 | Opened | The same |
| `team-authored/slide-size-screen16x9` | 1 | Opened | The same |
| `team-authored/slide-size-screen4x3` | 1 | Opened | The same |
| `team-authored/slide-size-slide35mm` | 1 | Opened | The same |
| `team-authored/slide-size-widescreen` | 1 | Opened | The same |
| `team-authored/smartart-build-branch` | 27 | Opened | The same |
| `team-authored/smartart-build-link` | 31 | Opened | The same |
| `team-authored/smartart-build-select` | 31 | Opened | The same |
| `team-authored/smartart-pictures` | 1 | Opened | The same |
| `team-authored/smartart-position-1` | 1 | Opened | The same |
| `team-authored/smartart-position-2` | 1 | Opened | The same |
| `team-authored/smartart-position-3` | 1 | Opened | The same |
| `team-authored/smartart-position-4` | 1 | Opened | The same |
| `team-authored/smartart-row` | 1 | Opened | The same |
| `team-authored/summary-zoom` | 3 | Opened | The same |
| `team-authored/svg-picture` | 1 | Opened | The same |
| `team-authored/table-border-conflicts` | 16 | Opened | The same |
| `team-authored/table-editing-after` | 8 | Opened | The same |
| `team-authored/table-editing-before` | 8 | Opened | The same |
| `team-authored/table-inset-borders` | 16 | Opened | The same |
| `team-authored/table-layout-and-borders` | 16 | Opened | The same |
| `team-authored/table-render-borders-notext` | 7 | Opened | The same |
| `team-authored/table-render-borders-text` | 7 | Opened | The same |
| `team-authored/table-row-growth` | 4 | Opened | The same |
| `team-authored/text-list-style-default-level-ignored` | 1 | Opened | The same |
| `team-authored/text-paragraph-default-run` | 1 | Opened | The same |
| `team-authored/theme-components` | 2 | Opened | The same |
| `team-authored/theme-components-libreoffice` | 2 | Opened | The 4 transitions without an effect are gone |
| `team-authored/transition-master` | 2 | Opened | The same |
| `team-authored/transition-settings` | 9 | Opened | The same |
| `team-authored/transitions-more` | 8 | Opened | The same |
| `team-authored/warps-powerpoint` | 4 | Opened | The same |
| `team-authored/zoom-slide-section` | 4 | Opened | One picture more: PowerPoint made a new one for a zoom |

## Not given to PowerPoint

The corpus has 179 decks of the PPTX family that are neither hostile nor malformed. These 59 were left out, so nothing is known about them from this run:

| Reason | Decks |
|---|---|
| More than 40 slides: PowerPoint for macOS stopped after a deck of 90 | `animations-builds`, `animations-edits`, `animations-entrance`, `animations-exit`, `animations-paths-all`, `animations-shape-edits`, `chart-view-defaults-pie-labels-1`, `chart-view-defaults-pie-labels-2`, `chart3d-kinds`, `chart3d-view`, `charts-axes`, `charts-default`, `charts-labels`, `frames-presets`, `frames-transitions-3`, `frames-transitions-4`, `numbering-labels`, `ppt-animation-builds-converted`, `ppt-animation-legacy-converted`, `ppt-animation-legacy-text-converted`, `ppt-transitions-converted`, `table-builtin-styles`, `table-render-chrome`, `table-render-styles`, `transitions-all` |
| Links to web pages, files, programs or mail addresses: they can bring up a notice; not tried | `conformance-text-strict`, `conformance-text-transitional`, `extension-table-properties`, `hyperlink-mail`, `hyperlink-open-file`, `hyperlink-open-pres`, `hyperlink-program`, `hyperlink-url`, `ppt-basic-legacy-converted`, `ppt-links-converted`, `ppt-round-trip-converted`, `ppt-text-legacy-converted`, `text-visual-features`, `variant-potm`, `variant-potx`, `variant-ppsm`, `variant-ppsx`, `variant-pptm`, `variant-pptx` |
| Links to files outside of the deck, or a CD sound: they can bring up a question; not tried | `powerpoint-media-embedded`, `powersharp-media-resaved`, `powersharp-objects-resaved`, `ppt-media-converted`, `ppt-ole-converted`, `svg-picture-link` |
| Changed by hand; PowerPoint for Windows refuses two of the four as they are | `placeholder-patched-cameo`, `placeholder-patched-first-in-z-order`, `placeholder-patched-layout-header-slide-image`, `placeholder-patched-type-fallback` |
| ActiveX controls: PowerPoint for macOS shows a notice, because it has none | `activex-controls`, `activex-forms-properties`, `powerpoint-media-player` |
| The region map: PowerPoint asks an online service for it | `chartex-regionmap` |
| A link that runs a macro: it can bring up a question; not tried | `hyperlink-macro` |
