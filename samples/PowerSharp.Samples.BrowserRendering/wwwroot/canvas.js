// Copyright (c) PowerSharp contributors. Licensed under the MIT license.
//
// The canvas: how many pixels it has on the screen, and a picture on it.

/** The width of the canvas in pixels of the screen: its width in CSS pixels times `devicePixelRatio`. */
export function widthInPixels(canvas) {
    return Math.max(1, Math.round(canvas.getBoundingClientRect().width * window.devicePixelRatio));
}

/**
 * Shows pixels as they are, without an image format in between. `pixels` has red, green, blue and alpha of each pixel, row by row, and alpha is not multiplied in: that is what
 * `RenderedImage.Pixels` holds and what `ImageData` wants.
 */
export function show(canvas, pixels, width, height) {
    // The canvas has one pixel for each pixel of the screen. Its size on the page comes from the style sheet; setting these two also clears it.
    canvas.width = width;
    canvas.height = height;
    canvas.style.aspectRatio = `${width} / ${height}`;
    canvas.getContext('2d').putImageData(new ImageData(new Uint8ClampedArray(pixels.buffer, pixels.byteOffset, pixels.byteLength), width, height), 0, 0);
}
