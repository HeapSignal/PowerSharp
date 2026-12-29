# Default theme in PowerPoint

Checks that PowerPoint opens a new deck with the default theme, and one with its dark variant, without a repair (TR-THM-007; T08.11.02). `DefaultThemeAcceptanceTests` in `tests/PowerSharp.Conformance` checks the same decks against the
schemas and loads them again.

## Procedure

1. Run the test with `POWERSHARP_POWERPOINT_DECKS` set to an empty folder outside the repository. It saves `features/layouts.pptx` and `features/layouts-dark.pptx` there.
2. Open both in PowerPoint. It may not offer a repair, and the dark deck has to have a dark background and light text on every slide.
3. Record the run below: date, PowerPoint version and platform, and every exception.

## Record

| Date | PowerPoint | Decks | Result |
|---|---|---|---|
| 2026-12-28 | 16.118.1 for macOS | default theme, dark variant | Both opened without a repair question, with 11 slides each; saved again without a loss |
| | Windows | | Not run yet. |
