# Default template in PowerPoint and LibreOffice

Checks that a new deck with one slide for each default layout opens without a repair (TR-DOM-010; T07.12.05). `DefaultTemplateAcceptanceTests` in `tests/PowerSharp.Conformance` checks the same deck against the schemas and loads it again.

## Procedure

1. Run the test with `POWERSHARP_POWERPOINT_DECKS` set to an empty folder outside the repository. It saves `features/layouts.pptx` there.
2. Open the deck in PowerPoint and in LibreOffice Impress. Neither may offer a repair, and all 11 slides have to be there. For LibreOffice, `eng/interop/open-in-libreoffice.sh <folder>/features/layouts.pptx` does it without a window and prints the
   number of slides.
3. Record the run below: date, program, version and platform, and every exception.

## Record

| Date | Program | Platform | Result |
|---|---|---|---|
| 2026-12-28 | PowerPoint 16.118.1 | macOS | Opened without a repair question, 11 slides with 11 layouts; saved again without a loss |
| | PowerPoint | Windows | Not run yet. |
| 2026-12-29 | LibreOffice 26.8.4.1 | macOS | Opened without an error and without a repair (`RepairPackage` off), 11 slides with 11 layouts |
