# Coverage of the effect catalog

Every preset of `EffectPresets`, its class, its number (`presetID`), its options and where its numbers and markup come from. `CatalogCompletenessTests` compares this table with the catalog.

A source is a deck of the corpus group `team-authored`, made in PowerPoint 16.0 build 20625 (Office 2019 retail) on 2026-12-22 by a script of `corpus/animation` ([preset-capture.md](preset-capture.md)), a deck `animations-model3d-*`, made in PowerPoint 16.0 build 20729 (Microsoft 365) on 2026-12-31, or a table of [MS-PPT] (`TimeEffectID`). An option marked "name only" has no captured markup, so it cannot be created.

## Without markup

- `custom` of each class stands for an effect of a file that has no preset.
- `blink` (emphasis 35): no value of `MsoAnimEffect` creates it in PowerPoint 2019.
- Instant and cycling color changes, italic and underline of Change Font Style, and Instant of Change Font Size: the object model refuses these options.
- The OLE verb Show has no markup of its own; `ObjectShow` stands for the preset of the first verb, which PowerPoint writes for Edit.

| Class | ID | Preset | Options | Source |
|---|---|---|---|---|
| Entrance | 0 | custom | None (name only) | [MS-PPT] TimeEffectID |
| Entrance | 1 | appear | None | animations-entrance |
| Entrance | 2 | fly | Top, Right, Bottom, Left, TopLeft, TopRight, BottomRight, BottomLeft | animations-entrance |
| Entrance | 3 | blinds | Horizontal, Vertical | animations-entrance |
| Entrance | 4 | box | In, Out | animations-entrance |
| Entrance | 5 | checkerboard | Across, Vertical | animations-entrance |
| Entrance | 6 | circle | In, Out | animations-entrance |
| Entrance | 7 | crawl | Top, Right, Bottom, Left, TopLeft, TopRight, BottomRight, BottomLeft | animations-entrance |
| Entrance | 8 | diamond | In, Out | animations-entrance |
| Entrance | 9 | dissolve | None | animations-entrance |
| Entrance | 10 | fade | None | animations-entrance |
| Entrance | 11 | flashOnce | None | animations-entrance |
| Entrance | 12 | peek | Top, Right, Bottom, Left | animations-entrance |
| Entrance | 13 | plus | In, Out | animations-entrance |
| Entrance | 14 | randomBars | Horizontal, Vertical | animations-entrance |
| Entrance | 15 | spiral | None | animations-entrance |
| Entrance | 16 | split | HorizontalIn, HorizontalOut, VerticalIn, VerticalOut | animations-entrance |
| Entrance | 17 | stretch | Top, Right, Bottom, Left, Across | animations-entrance |
| Entrance | 18 | strips | UpLeft, UpRight, DownRight, DownLeft | animations-entrance |
| Entrance | 19 | swivel | Horizontal, Vertical | animations-entrance |
| Entrance | 20 | wedge | None | animations-entrance |
| Entrance | 21 | wheel | Wheel1, Wheel2, Wheel3, Wheel4, Wheel8 | animations-entrance |
| Entrance | 22 | wipe | Top, Right, Bottom, Left | animations-entrance |
| Entrance | 23 | zoom | In, Out, InSlightly, InCenter, OutSlightly, OutBottom | animations-entrance |
| Entrance | 24 | randomEffects | None | animations-entrance |
| Entrance | 25 | boomerang | None | animations-entrance |
| Entrance | 26 | bounce | None | animations-entrance |
| Entrance | 27 | colorTypewriter | None | animations-entrance |
| Entrance | 28 | credits | None | animations-entrance |
| Entrance | 29 | easeInOut | None | animations-entrance |
| Entrance | 30 | float | None | animations-entrance |
| Entrance | 31 | growAndTurn | None | animations-entrance |
| Entrance | 34 | lightSpeed | None | animations-entrance |
| Entrance | 35 | pinwheel | None | animations-entrance |
| Entrance | 37 | riseUp | None | animations-entrance |
| Entrance | 38 | swish | None | animations-entrance |
| Entrance | 39 | thread | None | animations-entrance |
| Entrance | 40 | unfold | None | animations-entrance |
| Entrance | 41 | whip | None | animations-entrance |
| Entrance | 42 | ascend | None | animations-entrance |
| Entrance | 43 | centerRevolve | None | animations-entrance |
| Entrance | 45 | fadeAndSwivel | None | animations-entrance |
| Entrance | 47 | descend | None | animations-entrance |
| Entrance | 48 | sling | None | animations-entrance |
| Entrance | 49 | spinner | None | animations-entrance |
| Entrance | 50 | compress | None | animations-entrance |
| Entrance | 51 | magnify | None | animations-entrance |
| Entrance | 52 | curveUpDown | None | animations-entrance |
| Entrance | 53 | fadeAndZoom | In, InCenter | animations-entrance |
| Entrance | 54 | glide | None | animations-entrance |
| Entrance | 55 | expand | None | animations-entrance |
| Entrance | 56 | flip | None | animations-entrance |
| Entrance | 58 | fold | None | animations-entrance |
| Entrance | 60 | arrive | ObjectLeft, ObjectRight, ObjectBack, ObjectFront, ObjectCounterclockwise, ObjectClockwise, Right, Left, Up, Down, Clockwise, Counterclockwise | animations-model3d-arrive |
| Exit | 0 | custom | None (name only) | [MS-PPT] TimeEffectID |
| Exit | 1 | appear | None | animations-exit |
| Exit | 2 | fly | Top, Right, Bottom, Left, TopLeft, TopRight, BottomRight, BottomLeft | animations-exit |
| Exit | 3 | blinds | Horizontal, Vertical | animations-exit |
| Exit | 4 | box | In, Out | animations-exit |
| Exit | 5 | checkerboard | Across, Vertical | animations-exit |
| Exit | 6 | circle | In, Out | animations-exit |
| Exit | 7 | crawl | Top, Right, Bottom, Left, TopLeft, TopRight, BottomRight, BottomLeft | animations-exit |
| Exit | 8 | diamond | In, Out | animations-exit |
| Exit | 9 | dissolve | None | animations-exit |
| Exit | 10 | fade | None | animations-exit |
| Exit | 11 | flashOnce | None | animations-exit |
| Exit | 12 | peek | Top, Right, Bottom, Left | animations-exit |
| Exit | 13 | plus | In, Out | animations-exit |
| Exit | 14 | randomBars | Horizontal, Vertical | animations-exit |
| Exit | 15 | spiral | None | animations-exit |
| Exit | 16 | split | HorizontalIn, HorizontalOut, VerticalIn, VerticalOut | animations-exit |
| Exit | 17 | stretch | Top, Right, Bottom, Left, Across | animations-exit |
| Exit | 18 | strips | UpLeft, UpRight, DownRight, DownLeft | animations-exit |
| Exit | 19 | swivel | Horizontal, Vertical | animations-exit |
| Exit | 20 | wedge | None | animations-exit |
| Exit | 21 | wheel | Wheel1, Wheel2, Wheel3, Wheel4, Wheel8 | animations-exit |
| Exit | 22 | wipe | Top, Right, Bottom, Left | animations-exit |
| Exit | 23 | zoom | Out, In, InSlightly, InBottom, OutSlightly, OutCenter | animations-exit |
| Exit | 24 | randomEffects | None | animations-exit |
| Exit | 25 | boomerang | None | animations-exit |
| Exit | 26 | bounce | None | animations-exit |
| Exit | 27 | colorTypewriter | None | animations-exit |
| Exit | 28 | credits | None | animations-exit |
| Exit | 29 | easeInOut | None | animations-exit |
| Exit | 30 | float | None | animations-exit |
| Exit | 31 | growAndTurn | None | animations-exit |
| Exit | 34 | lightSpeed | None | animations-exit |
| Exit | 35 | pinwheel | None | animations-exit |
| Exit | 37 | riseUp | None | animations-exit |
| Exit | 38 | swish | None | animations-exit |
| Exit | 39 | thread | None | animations-exit |
| Exit | 40 | unfold | None | animations-exit |
| Exit | 41 | whip | None | animations-exit |
| Exit | 42 | ascend | None | animations-exit |
| Exit | 43 | centerRevolve | None | animations-exit |
| Exit | 45 | fadeAndSwivel | None | animations-exit |
| Exit | 47 | descend | None | animations-exit |
| Exit | 48 | sling | None | animations-exit |
| Exit | 49 | spinner | None | animations-exit |
| Exit | 50 | compress | None | animations-exit |
| Exit | 51 | magnify | None | animations-exit |
| Exit | 52 | curveUpDown | None | animations-exit |
| Exit | 53 | fadeAndZoom | Out, OutCenter | animations-exit |
| Exit | 54 | glide | None | animations-exit |
| Exit | 55 | expand | None | animations-exit |
| Exit | 56 | flip | None | animations-exit |
| Exit | 58 | fold | None | animations-exit |
| Exit | 60 | leave | ObjectLeft, ObjectRight, ObjectBack, ObjectFront, ObjectCounterclockwise, ObjectClockwise, Right, Left, Up, Down, Clockwise, Counterclockwise | animations-model3d-leave |
| Emphasis | 0 | custom | None (name only) | [MS-PPT] TimeEffectID |
| Emphasis | 1 | changeFillColor | Instant (name only), Gradual, GradualAndCycleClockwise (name only), GradualAndCycleCounterClockwise (name only) | [MS-PPT] TimeEffectID, animations-emphasis |
| Emphasis | 2 | changeFont | None | animations-emphasis |
| Emphasis | 3 | changeFontColor | Instant (name only), Gradual, GradualAndCycleClockwise (name only), GradualAndCycleCounterClockwise (name only) | animations-effects, animations-emphasis |
| Emphasis | 4 | changeFontSize | Instant (name only), Gradual | animations-effects, animations-emphasis |
| Emphasis | 5 | changeFontStyle | FontBold, FontItalic (name only), FontUnderline (name only) | animations-effects, animations-emphasis |
| Emphasis | 6 | growShrink | None | animations-emphasis |
| Emphasis | 7 | changeLineColor | Instant (name only), Gradual, GradualAndCycleClockwise (name only), GradualAndCycleCounterClockwise (name only) | animations-effects, animations-emphasis |
| Emphasis | 8 | spin | None | animations-emphasis |
| Emphasis | 9 | transparency | None | animations-emphasis |
| Emphasis | 10 | boldFlash | None | animations-emphasis |
| Emphasis | 14 | blast | None | animations-emphasis |
| Emphasis | 15 | boldReveal | None | animations-emphasis |
| Emphasis | 16 | brushOnColor | None | animations-emphasis |
| Emphasis | 18 | brushOnUnderline | None | animations-emphasis |
| Emphasis | 19 | colorBlend | None | animations-emphasis |
| Emphasis | 20 | colorWave | None | animations-emphasis |
| Emphasis | 21 | complementaryColor | None | animations-emphasis |
| Emphasis | 22 | complementaryColor2 | None | animations-emphasis |
| Emphasis | 23 | contrastingColor | None | animations-emphasis |
| Emphasis | 24 | darken | None | animations-emphasis |
| Emphasis | 25 | desaturate | None | animations-emphasis |
| Emphasis | 26 | pulse | None | animations-emphasis |
| Emphasis | 27 | flicker | None | animations-emphasis |
| Emphasis | 28 | growWithColor | None | animations-emphasis |
| Emphasis | 30 | lighten | None | animations-emphasis |
| Emphasis | 31 | styleEmphasis | None | animations-emphasis |
| Emphasis | 32 | teeter | None | animations-emphasis |
| Emphasis | 33 | verticalGrow | None | animations-emphasis |
| Emphasis | 34 | wave | None | animations-emphasis |
| Emphasis | 35 | blink | None (name only) | [MS-PPT] TimeEffectID |
| Emphasis | 36 | shimmer | None | animations-entrance |
| Emphasis | 37 | turntable | ObjectLeft, ObjectRight, ObjectBack, ObjectFront, ObjectCounterclockwise, ObjectClockwise, Right, Left, Up, Down, Clockwise, Counterclockwise | animations-model3d-turntable |
| Emphasis | 38 | swing | ObjectLeft, ObjectRight, ObjectBack, ObjectFront, ObjectCounterclockwise, ObjectClockwise, Right, Left, Up, Down, Clockwise, Counterclockwise | animations-model3d-swing |
| Emphasis | 39 | jumpAndTurn | ObjectLeft, ObjectRight, ObjectBack, ObjectFront, ObjectCounterclockwise, ObjectClockwise, Right, Left, Up, Down, Clockwise, Counterclockwise | animations-model3d-jump |
| MotionRoute | 0 | motionUser | None | animations-paths |
| MotionRoute | 1 | motionCircle | None | animations-paths |
| MotionRoute | 2 | motionRightTriangle | None | animations-paths-all |
| MotionRoute | 3 | motionDiamond | None | animations-paths-all |
| MotionRoute | 4 | motionHexagon | None | animations-paths-all |
| MotionRoute | 5 | motion5PointStar | None | animations-paths-all |
| MotionRoute | 6 | motionCrescentMoon | None | animations-paths-all |
| MotionRoute | 7 | motionSquare | None | animations-paths-all |
| MotionRoute | 8 | motionTrapezoid | None | animations-paths-all |
| MotionRoute | 9 | motionHeart | None | animations-paths-all |
| MotionRoute | 10 | motionOctagon | None | animations-paths-all |
| MotionRoute | 11 | motion6PointStar | None | animations-paths-all |
| MotionRoute | 12 | motionFootball | None | animations-paths-all |
| MotionRoute | 13 | motionEqualTriangle | None | animations-paths-all |
| MotionRoute | 14 | motionParallelogram | None | animations-paths-all |
| MotionRoute | 15 | motionPentagon | None | animations-paths-all |
| MotionRoute | 16 | motion4PointStar | None | animations-paths-all |
| MotionRoute | 17 | motion8PointStar | None | animations-paths-all |
| MotionRoute | 18 | motionTeardrop | None | animations-paths-all |
| MotionRoute | 19 | motionPointyStar | None | animations-paths-all |
| MotionRoute | 20 | motionCurvedSquare | None | animations-paths-all |
| MotionRoute | 21 | motionCurvedX | None | animations-paths-all |
| MotionRoute | 22 | motionVerticalFigure8 | None | animations-paths-all |
| MotionRoute | 23 | motionCurvyStar | None | animations-paths-all |
| MotionRoute | 24 | motionLoopdeLoop | None | animations-paths-all |
| MotionRoute | 25 | motionBuzzsaw | None | animations-paths-all |
| MotionRoute | 26 | motionHorizontalFigure8 | None | animations-paths-all |
| MotionRoute | 27 | motionPeanut | None | animations-paths-all |
| MotionRoute | 28 | motionFigure8Four | None | animations-paths-all |
| MotionRoute | 29 | motionNeutron | None | animations-paths-all |
| MotionRoute | 30 | motionSwoosh | None | animations-paths-all |
| MotionRoute | 31 | motionBean | None | animations-paths-all |
| MotionRoute | 32 | motionPlus | None | animations-paths-all |
| MotionRoute | 33 | motionInvertedTriangle | None | animations-paths-all |
| MotionRoute | 34 | motionInvertedSquare | None | animations-paths-all |
| MotionRoute | 35 | motionLeft | None | animations-paths |
| MotionRoute | 36 | motionTurnRight | None | animations-paths |
| MotionRoute | 37 | motionArcDown | None | animations-paths |
| MotionRoute | 38 | motionZigzag | None | animations-paths-all |
| MotionRoute | 39 | motionSCurve2 | None | animations-paths-all |
| MotionRoute | 40 | motionSineWave | None | animations-paths-all |
| MotionRoute | 41 | motionBounceLeft | None | animations-paths-all |
| MotionRoute | 42 | motionDown | None | animations-paths |
| MotionRoute | 43 | motionTurnUp | None | animations-paths |
| MotionRoute | 44 | motionArcUp | None | animations-paths |
| MotionRoute | 45 | motionHeartbeat | None | animations-paths-all |
| MotionRoute | 46 | motionSpiralRight | None | animations-paths-all |
| MotionRoute | 47 | motionWave | None | animations-paths-all |
| MotionRoute | 48 | motionCurvyLeft | None | animations-paths-all |
| MotionRoute | 49 | motionDiagonalDownRight | None | animations-paths-all |
| MotionRoute | 50 | motionTurnDown | None | animations-paths |
| MotionRoute | 51 | motionArcLeft | None | animations-paths |
| MotionRoute | 52 | motionFunnel | None | animations-paths-all |
| MotionRoute | 53 | motionSpring | None | animations-paths-all |
| MotionRoute | 54 | motionBounceRight | None | animations-paths-all |
| MotionRoute | 55 | motionSpiralLeft | None | animations-paths-all |
| MotionRoute | 56 | motionDiagonalUpRight | None | animations-paths-all |
| MotionRoute | 57 | motionTurnUpRight | None | animations-paths |
| MotionRoute | 58 | motionArcRight | None | animations-paths |
| MotionRoute | 59 | motionSCurve1 | None | animations-paths-all |
| MotionRoute | 60 | motionDecayingWave | None | animations-paths-all |
| MotionRoute | 61 | motionCurvyRight | None | animations-paths-all |
| MotionRoute | 62 | motionStairsDown | None | animations-paths-all |
| MotionRoute | 63 | motionRight | None | animations-paths |
| MotionRoute | 64 | motionUp | None | animations-paths |
| MediaCall | 0 | custom | None (name only) | [MS-PPT] TimeEffectID |
| MediaCall | 1 | mediaPlay | None | animations-media-verbs |
| MediaCall | 2 | mediaPause | None | animations-media-verbs |
| MediaCall | 3 | mediaStop | None | animations-media-verbs |
| OleVerb | 0 | custom | None | animations-media-verbs |
| OleVerb | 1 | oleObjectOpen | None | animations-media-verbs |
