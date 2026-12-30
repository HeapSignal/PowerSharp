# Picture corrections

What `PictureCorrections` of `PowerSharp.Imaging` does (T10.13.01, FR-FMT-170), where the formulas come from, and what is not known. [MS-ODRAWXML] names the corrections and the ranges of their values (`a14:brightnessContrast`, `a14:saturation`, `a14:colorTemperature`, `a14:sharpenSoften`), not what they do to a pixel.

Measured on 30 December 2026: PowerPoint 16.0 build 20729 for Windows applied 29 corrections to a test picture of 270 by 180 pixels, and the baked PNG files were taken out of the deck (`eng/windows/office/New-PictureCorrections.ps1`). The picture has a gray wedge with all 256 values, 27 swatches, a sharp edge and noisy detail. The formulas below are the team's own and were fitted to those pixels. No result is off by more than 2 levels of 255, and the SSIM is at least 0.999 in every channel.

## Formulas

All of them work on straight sRGB bytes and leave the alpha alone. Results are rounded half up, as in PowerPoint. x is a value from 0 to 1.

| Correction | Formula |
|---|---|
| Brightness b > 0 | White from x = 1 - b on. Below, a line through black with the slope 1 / ((1 - b)(1 - 0.5848 b)) up to the knee at x = 0.372 (1 - b); from the knee to (1 - b, 1) a line plus the bend 0.0723 b u (1 - u), where u goes from 0 to 1 between the two |
| Brightness b < 0, d = -b | The slope is q + (1 - q)(1 - d) / (1 + 0.6735 d) with q = 0.0317, the knee is at x = 0.372 + 0.628 d (0.578 + 0.422 d), and the end is (1, 1 - d), or the line itself where that is higher; the bend is -0.0554 d (1 - d) u (1 - u). So -100 % is not black: white becomes 8 |
| Contrast c > 0 | x + w (L(x) - x), where w = min(2 c, 1) and L is the logistic curve through (0, 0), (0.5, 0.5) and (1, 1) with the steepness 6.2 + 4.4 c. At 1 the values below the middle become 0 and the others 255 |
| Contrast c < 0 | The inverse of the curve of -c. At -1 all is 127 or 128 |
| Saturation s | HSL, with hue and lightness kept: the saturation S becomes S s for s <= 1 and S^(1/s) above |
| Temperature T | Each channel alone gets the brightness curve whose slope at black is g^p, where g is the share of the channel (linear sRGB) in the light of a black body of 6,500 K over that at T, and p is 0.68 for red, 0.7 for green and 0.6 for blue. The black body is that of M. Krystek, Color Research and Application 10 (1985) |
| Softness a < 0 | A Gaussian blur of each channel with the deviation 0.1675 + 1.034 abs(a) + 0.141 a^2 pixels |
| Sharpness a > 0 | D = Y - Y blurred with the same deviation, Y = 0.299 R + 0.587 G + 0.114 B; 3 a D min(abs(D) / 12.75, 1) is added to all three channels |

A temperature is that of the light in the picture, so a low one makes the picture bluer. The blur is one of the premultiplied colors; beyond the edges the pixels of the edge go on.

## How near they are

SSIM of the luma / of the worst channel (window of spec 36 section 6.3), before and after the fit, and the largest difference of a channel after it. The parameters come from the rows "fit" only. "exponents": the curve is that of the brightness rows, and only the three exponents p were read from the temperatures, from all six of them.

| Correction | Value | Role | Before | After | Largest difference |
|---|---|---|---|---|---|
| brightness | -1 | fit | 0.4024 / 0.4132 | 1.0000 / 1.0000 | 1 |
| brightness | -0.5 | fit | 0.6191 / 0.5940 | 0.9999 / 0.9999 | 1 |
| brightness | -0.2 | held out | 0.9008 / 0.8871 | 0.9992 / 0.9991 | 1 |
| brightness | 0.2 | held out | 0.8702 / 0.7916 | 0.9993 / 0.9993 | 1 |
| brightness | 0.5 | fit | 0.8002 / 0.7580 | 0.9999 / 0.9999 | 1 |
| brightness | 1 | fit | 1.0000 / 1.0000 | 1.0000 / 1.0000 | 0 |
| contrast | -1 | held out | 0.9997 / 0.9992 | 1.0000 / 1.0000 | 0 |
| contrast | -0.5 | held out | 0.8300 / 0.7710 | 0.9995 / 0.9994 | 2 |
| contrast | -0.2 | held out | 0.8975 / 0.8063 | 0.9997 / 0.9997 | 1 |
| contrast | 0.2 | fit | 0.9626 / 0.9589 | 0.9995 / 0.9994 | 1 |
| contrast | 0.5 | fit | 0.9285 / 0.9071 | 0.9992 / 0.9991 | 1 |
| contrast | 1 | fit | 1.0000 / 1.0000 | 1.0000 / 1.0000 | 0 |
| saturation | 0 | fit | 0.7453 / 0.7453 | 1.0000 / 1.0000 | 0 |
| saturation | 0.33 | fit | 0.8382 / 0.8255 | 1.0000 / 1.0000 | 0 |
| saturation | 0.66 | fit | 0.9427 / 0.9001 | 1.0000 / 1.0000 | 1 |
| saturation | 2 | fit | 0.9379 / 0.8761 | 1.0000 / 1.0000 | 1 |
| saturation | 4 | fit | 0.8083 / 0.8036 | 1.0000 / 1.0000 | 1 |
| temperature | 4700 | exponents | 0.9937 / 0.8889 | 1.0000 / 0.9994 | 2 |
| temperature | 5300 | exponents | 0.9978 / 0.8965 | 1.0000 / 0.9997 | 1 |
| temperature | 5900 | exponents | 0.9995 / 0.9098 | 1.0000 / 0.9999 | 1 |
| temperature | 7200 | exponents | 0.9966 / 0.9430 | 1.0000 / 0.9998 | 1 |
| temperature | 8800 | exponents | 0.9901 / 0.9190 | 1.0000 / 0.9995 | 1 |
| temperature | 11200 | exponents | 0.9845 / 0.9040 | 0.9999 / 0.9992 | 1 |
| sharpen | -1 | fit | 0.9927 / 0.9830 | 1.0000 / 0.9999 | 1 |
| sharpen | -0.5 | fit | 0.9950 / 0.9441 | 1.0000 / 1.0000 | 1 |
| sharpen | -0.2 | fit | 0.9992 / 0.9982 | 1.0000 / 1.0000 | 1 |
| sharpen | 0.2 | held out | 0.9954 / 0.9935 | 1.0000 / 1.0000 | 1 |
| sharpen | 0.5 | held out | 0.9780 / 0.9064 | 0.9999 / 0.9996 | 1 |
| sharpen | 1 | fit | 0.9012 / 0.7245 | 1.0000 / 0.9999 | 2 |

The numbers of the held-out rows played no part in the constants, but their pictures were seen while the form of the formulas was chosen.

## Not measured

- Brightness and contrast at once. Brightness first is an assumption.
- A contrast between 0.5 and 1 (and between -1 and -0.5): the steepness 4.2 / (1 - c) there only joins the measured ends.
- Temperatures below 4,700 K. The share of blue in the light of a black body falls to nothing at about 1,900 K, and the formula keeps it at 0.001 there.
- Pictures of another size. The deviation of the blur is taken as pixels of the picture; it could also grow with the picture.
- Pictures with transparent pixels, a photograph, and several kinds of correction at once.

## How to settle them

Add the cases to `eng/windows/office/New-PictureCorrections.ps1` and run the step `corrections` (docs/dev/windows-tasks.md). PowerPoint has to apply the corrections itself through the object model, because it shows the baked picture of a file and not the values beside it. The baked `image*.png` of the package has the exact pixels, without the scaling of an export.

## Values alone do nothing

PowerPoint for macOS 16.118.1 shows a correction only when the picture beside it is corrected already (measured on 29 December 2026). A deck had the same picture once without a correction and 17 times with an `a14:imgLayer` whose values were not baked into the main picture:

| Correction | Values |
|---|---|
| Brightness and contrast | 40 and -40 percent brightness; 40 and -40 percent contrast; 20 percent of both |
| Saturation | 0, 66, 200 and 400 percent |
| Temperature | 4,700, 5,900, 7,200 and 11,200 K |
| Sharpness | -50, -25, 25 and 50 percent |

PowerPoint opened it without a question. Its PDF file has one image object, the picture of the file within 1 level per channel, for all 18 places (`pdfimages -list` shows the same object number, and `pdfimages -png` the same pixels 18 times). So the values are a note for the next edit, and what is seen is the main picture. Artistic effects were not in the deck; they stand in the same layer.

What follows for files that PowerSharp writes: the corrected pixels have to be in the main picture. `WithPictureCorrections` and the operation `setPictureCorrections` do that (FR-FMT-170, T10.13.02). A caller who sets `Blip.ImageLayer` alone gets a picture that looks uncorrected in PowerPoint and in our renderer, which draws the main picture too. No formula can be read from such a deck.

## Pictures out of PowerPoint for macOS

Learned while the recolor presets were compared (T10.12.03, 29 December 2026, PowerPoint for macOS 16.118.1); it holds for any effect on the pixels of a picture.

- The PDF file of PowerPoint holds a picture with an `a:blip` effect as pixels at 300 dots an inch, and one without an effect in its own size. `pdfimages -png` takes them out unchanged, in the order of the shapes. Some are JPEG: a picture without an effect and with a grain of single pixels came back with an SSIM of 0.939, one of flat fields with 1.000.
- Do not compare a drawing of the page. Poppler (26.08.0) makes each picture a pixel wider and higher. At 1280 pixels a slide the flat fields without an effect fall from 1.000 to 0.925 through that alone, and at 4,000 pixels it still shows.
- Put a picture without an effect beside the others. Its score is what the reference can reach at best.
