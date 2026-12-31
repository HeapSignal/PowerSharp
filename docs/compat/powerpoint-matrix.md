# PowerPoint matrix

Which versions of PowerPoint opened the compatibility corpus without a repair (NFR-NFR-240, NFR-NFR-243). The [viewer matrix](viewer-matrix.md) has the other programs.

## The check

```powershell
dotnet run tools/CompatRunner/PowerPointOpenCheck.cs -- --out artifacts/compat
```

It writes the 24 families of `corpus/compat` as PPTX and PPT and opens each file with `OpenAndRepair` off, so that PowerPoint refuses a file that it would have to repair. A damaged file goes with them and must be refused. The result of each file is in `compat-powerpoint.tsv`, and the last line that the program prints is the row for the table below. The nightly job `powerpoint` runs it on the reference runner, and the step `compat` of [Windows tasks](../dev/windows-tasks.md) on any PC with PowerPoint.

Automation starts one version of PowerPoint, the one that Windows has registered. The program names other versions that are installed and were not asked. Those, the versions that the computer does not have and PowerPoint for Mac are in list A of the [viewer matrix](viewer-matrix.md#a-powerpoint), which a person goes through before a release. The check does not look at the slides; step 2 of that list does.

## Results

| Date | PowerPoint | PPTX | PPT | Damaged file refused |
|---|---|---|---|---|
| 2026-12-31 | PowerPoint 16.0 (20729) on windows | 24 of 24 | 24 of 24 | passed |

## Versions without a result

PowerPoint 2007 SP3, 2010, 2013, 2016, 2021, 2024, Microsoft 365 and PowerPoint for Mac. The version above is PowerPoint 2019; its number 16.0 is also that of 2016 and of everything later, so the build tells them apart.
