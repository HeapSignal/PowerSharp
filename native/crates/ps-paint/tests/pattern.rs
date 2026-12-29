//! Repeated tiles (T26.07.05, FR-RAS-137): `pattern.txt` has the pixels of the managed rasterizer for tiles that show an image.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

mod support;

use ps_geom::bounds::Rect;
use ps_geom::matrix::Matrix;
use ps_paint::pattern::{Layout, draw_image};
use ps_paint::space::PaintSpace;
use ps_raster::simd::Kernels;
use ps_raster::{Cancel, ImageRef, PixelBox, Shader, SurfaceMut};
use support::{cases, fixture, matrix, numbers, rect, shade, texture};

/// The tile of a layout with an image over all of it.
fn tile(layout: &Layout, image: &ImageRef<'_>) -> Vec<u8> {
    let mut pixels = vec![0; layout.pixels() as usize * 4];
    let mut target = SurfaceMut::from_slice(&mut pixels, layout.width, layout.height).unwrap();
    for part in layout.whole().boxes() {
        draw_image(image, layout, &part, &mut target, Cancel::NEVER).unwrap();
    }
    pixels
}

#[test]
fn every_pattern_is_bit_exact() {
    let text = fixture("pattern.txt");
    let cases = cases(&text, "pattern.");
    // Seven scales.
    assert_eq!(cases.len(), 7 * 6);
    for (fields, expected) in cases {
        let size = numbers(&fields[1..3]);
        let space = PaintSpace::new(&matrix(&fields[3..9]), &matrix(&fields[9..15])).unwrap();
        let layout = Layout::new(&rect(&fields[15..19]), space);
        let texels = texture(size[0], size[1]);
        let image = ImageRef::from_slice(&texels, size[0], size[1]).unwrap();
        let tile = tile(&layout, &image);
        let tile = ImageRef::from_slice(&tile, layout.width, layout.height).unwrap();
        assert_eq!(shade(&layout.shader(tile), 64), expected, "{}", fields[0]);
    }
}

#[test]
fn a_full_tile_has_no_seams() {
    let rect = Rect {
        x: 0.3,
        y: -0.7,
        width: 7.3,
        height: 5.9,
    };
    let color = [90, 60, 30, 120];
    let image = ImageRef::from_slice(&color, 1, 1).unwrap();
    for scale in [0.5, 0.75, 1.0, 1.25, 1.7, 2.0, 4.0] {
        for turn in [
            Matrix([scale, 0.0, 0.0, -scale, 0.4, 0.6]),
            Matrix([
                scale * 0.8,
                scale * 0.6,
                -scale * 0.6,
                scale * 0.8,
                0.4,
                0.6,
            ]),
        ] {
            let space = PaintSpace::new(&Matrix::IDENTITY, &turn).unwrap();
            let layout = Layout::new(&rect, space);
            let tile = tile(&layout, &image);
            let tile = ImageRef::from_slice(&tile, layout.width, layout.height).unwrap();
            let shader = layout.shader(tile);
            for y in -40..40 {
                let mut row = [[0; 4]; 100];
                shader.shade(Kernels::best(), -50, y, &mut row);
                assert!(row.iter().all(|&pixel| pixel == color), "{scale} {y}");
            }
        }
    }
}

#[test]
fn a_tile_has_whole_pixels_and_its_transform_fills_them() {
    let rect = Rect {
        x: 1.0,
        y: 2.0,
        width: 7.0,
        height: 5.0,
    };
    let current = Matrix([-1.35, 0.0, 0.0, 0.01, 0.0, 0.0]);
    let space = PaintSpace::new(&Matrix::IDENTITY, &current).unwrap();

    let layout = Layout::new(&rect, space);

    // 9.45 pixels and 0.05 pixels.
    assert_eq!((layout.width, layout.height), (9, 1));
    assert!(layout.flip_x && !layout.flip_y);
    let transform = layout.transform();
    let [left, top] = transform.map([1.0, 2.0]);
    let [right, bottom] = transform.map([8.0, 7.0]);
    for (actual, expected) in [(left, 9.0), (top, 0.0), (right, 0.0), (bottom, 1.0)] {
        assert!((actual - expected).abs() < 1e-5, "{actual} {expected}");
    }
}

/// The shader reads nothing but the part for the pixels that it is asked for: other texels can have any value.
#[test]
fn a_part_has_every_texel_that_is_read() {
    let rect = Rect {
        x: 0.3,
        y: -0.7,
        width: 40.0,
        height: 30.0,
    };
    let (sin, cos) = (0.6, 0.8);
    let mut smaller = 0;
    for turn in [
        Matrix([2.0, 0.0, 0.0, 2.0, 5.4, 0.6]),
        Matrix([-2.0, 0.0, 0.0, 2.0, 5.4, 0.6]),
        Matrix([2.0 * cos, 2.0 * sin, -2.0 * sin, 2.0 * cos, 5.4, 0.6]),
        Matrix([2.0, 0.0, 0.7, 1.5, 100_000.25, -70_000.5]),
        Matrix([0.0, 3.0, -3.0, 0.0, 0.0, 0.0]),
    ] {
        let space = PaintSpace::new(&Matrix::IDENTITY, &turn).unwrap();
        let layout = Layout::new(&rect, space);
        let (width, height) = (layout.width, layout.height);
        let texels = texture(width, height);
        let whole = ImageRef::from_slice(&texels, width, height).unwrap();
        for [left, top] in [[0, 0], [-37, 11], [41, -90], [100_013, -70_007], [75, 55]] {
            let pixels = PixelBox {
                left,
                top,
                right: left + 13,
                bottom: top + 9,
            };
            let part = layout.read_for(&pixels);
            let mut known = vec![0xA5; texels.len()];
            let mut count = 0;
            for kept in part.boxes() {
                for y in kept.top..kept.bottom {
                    let at = |x: i32| (y as usize * width as usize + x as usize) * 4;
                    let row = at(kept.left)..at(kept.right);
                    known[row.clone()].copy_from_slice(&texels[row]);
                    count += kept.width() as u64;
                }
            }
            assert_eq!(count, part.pixels());
            smaller += usize::from(part.pixels() * 2 < layout.pixels());
            let known = ImageRef::from_slice(&known, width, height).unwrap();
            for y in pixels.top..pixels.bottom {
                let row = |tile| {
                    let mut row = [[0; 4]; 13];
                    layout
                        .shader(tile)
                        .shade(Kernels::best(), left, y, &mut row);
                    row
                };
                assert_eq!(row(known), row(whole), "{turn:?} {left} {top} {y}");
            }
        }
    }
    assert!(smaller >= 20, "{smaller}");
}

#[test]
fn a_part_over_the_end_of_the_tile_has_two_ranges() {
    let rect = Rect {
        x: 0.0,
        y: 0.0,
        width: 100.0,
        height: 50.0,
    };
    let space = PaintSpace::new(&Matrix::IDENTITY, &Matrix::IDENTITY).unwrap();
    let layout = Layout::new(&rect, space);
    let part = |left, right| {
        let pixels = PixelBox {
            left,
            top: 10,
            right,
            bottom: 20,
        };
        let part = layout.read_for(&pixels);
        part.boxes()
            .map(|pixels| [pixels.left, pixels.top, pixels.right, pixels.bottom])
            .collect::<Vec<_>>()
    };

    assert_eq!(part(30, 40), [[30, 10, 40, 20]]);
    // Over the end of the tile: two ranges of columns.
    assert_eq!(part(95, 110), [[95, 10, 100, 20], [0, 10, 10, 20]]);
    assert_eq!(part(-10, 5), [[90, 10, 100, 20], [0, 10, 5, 20]]);
    assert_eq!(part(0, 100), [[0, 10, 100, 20]]);
}
