//! Glyph runs (T26.06.04, FR-RAS-090 to FR-RAS-095). Their pixels are compared with the managed rasterizer by `SceneParityTests`.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(clippy::unwrap_used, clippy::indexing_slicing, clippy::panic)]

mod page;
#[path = "../../ps-dl/tests/support/mod.rs"]
mod support;

use ps_compose::Scratch;
use ps_dl::DecodeLimits;
use ps_geom::glyph_transform::GlyphPlacement;
use ps_geom::matrix::Matrix;
use ps_raster::glyph_mask_cache::GlyphKey;
use ps_raster::{Alone, Budget};
use support::*;

const SCENES: [&str; 7] = [
    "ligature-clusters",
    "rtl-run",
    "size-huge",
    "size-tiny",
    "stroked",
    "synthetic-bold-oblique",
    "vertical-mixed",
];

#[test]
fn the_cache_does_not_change_a_pixel_of_the_scenes() {
    let folder = concat!(
        env!("CARGO_MANIFEST_DIR"),
        "/../../../tests/fixtures/psdl/glyph-"
    );
    // Miri takes a thousand times as long: a quarter of the size, and one scale for each scene. Every scene still draws all of its
    // glyphs without a cache, with one that is too small for them and with one that keeps them.
    let (side, part) = if cfg!(miri) { (100, 0.25) } else { (400, 1.0) };
    let mut kept = 0;
    for (index, scene) in SCENES.into_iter().enumerate() {
        let bytes = std::fs::read(format!("{folder}{scene}.psdl")).unwrap();
        let list = ps_dl::decode(&bytes, &DecodeLimits::default()).unwrap();
        for (step, scale) in [0.8, 1.0, 1.7].into_iter().enumerate() {
            if cfg!(miri) && step != index % 3 {
                continue;
            }
            let scale = scale * part;
            let transform = Matrix([scale, 0.0, 0.0, scale, 0.3, 0.1]);
            let mut without = Scratch::with_glyph_cache(0);
            let expected = page::draw(&list, transform, side, &mut without, None, None).unwrap();
            assert!(expected.iter().any(|&byte| byte != 0), "{scene}");
            for bytes in [3_000, 4 << 20] {
                let mut scratch = Scratch::with_glyph_cache(bytes);
                let actual = page::draw(&list, transform, side, &mut scratch, None, None);
                assert!(actual.unwrap() == expected, "{scene} {scale} {bytes}");
            }
            kept += 1;
        }
    }
    assert_eq!(kept, if cfg!(miri) { 7 } else { 21 });
}

/// Outline numbers of one list are other outlines in the next, so a mask that is found by its number alone shows here.
#[test]
fn masks_of_other_pages_do_not_change_a_pixel() {
    let folder = concat!(
        env!("CARGO_MANIFEST_DIR"),
        "/../../../tests/fixtures/psdl/glyph-"
    );
    // Miri takes a thousand times as long: a quarter of the size, and the scenes with the fewest pixels.
    let scenes: &[&str] = if cfg!(miri) {
        &["ligature-clusters", "rtl-run", "vertical-mixed"]
    } else {
        &SCENES
    };
    let read = |scene: &&str| {
        let bytes = std::fs::read(format!("{folder}{scene}.psdl")).unwrap();
        ps_dl::decode(&bytes, &DecodeLimits::default()).unwrap()
    };
    let lists: Vec<_> = scenes.iter().map(read).collect();
    let (side, part, rounds) = if cfg!(miri) {
        (100, 0.25, 2)
    } else {
        (400, 1.0, 3)
    };
    let draw = |list, scratch: &mut Scratch, budget: &Budget| {
        let place = (Matrix([part, 0.0, 0.0, part, 0.0, 0.0]), [side, side]);
        page::draw_paid(budget, &Alone, list, place, scratch, (None, None)).unwrap()
    };
    let draw_alone = |list| {
        let budget = Budget::new(1 << 30);
        draw(list, &mut Scratch::with_glyph_cache(0), &budget)
    };
    let expected: Vec<_> = lists.iter().map(draw_alone).collect();
    // The second one is too small to keep masks from page to page.
    for limit in [1 << 30, 32 << 20] {
        let budget = Budget::new(limit);
        let mut scratch = Scratch::new();
        for round in 0..rounds {
            for ((list, expected), scene) in lists.iter().zip(&expected).zip(scenes) {
                let actual = draw(list, &mut scratch, &budget);
                assert!(actual == *expected, "{scene} {round} {limit}");
            }
        }
        scratch.release(&budget);
        assert_eq!(budget.used(), 0);
    }
}

#[test]
fn places_with_the_same_rounding_share_a_mask() {
    let key = |size: f32, x: f32, y: f32| {
        let glyph = Matrix([size, 0.0, 0.0, -size, x, y]);
        let placement = GlyphPlacement::new(&glyph, &Matrix::IDENTITY).unwrap();
        GlyphKey::new(7, &placement, true)
    };
    let step = 1.0 / 64.0;

    // Quarters round half up: 5.125 is the second quarter, and whole pixels do not count.
    assert_eq!(key(12.0, 5.124, 3.0), key(12.0, 9.0, 8.0));
    assert_eq!(key(12.0, 5.125, 3.0), key(12.0, 5.25, 3.0));
    assert_ne!(key(12.0, 5.124, 3.0), key(12.0, 5.125, 3.0));
    assert_ne!(key(12.0, 5.0, 3.25), key(12.0, 5.25, 3.0));
    // A quarter below a pixel, and rounded up to it.
    assert_eq!(key(12.0, -0.25, 0.0), key(12.0, 3.75, 0.0));
    assert_eq!(key(12.0, -0.125, 0.0), key(12.0, 0.0, 0.0));
    // Sizes in 1/64 pixel, halves away from zero.
    assert_eq!(key(12.0 + (step * 0.49), 0.0, 0.0), key(12.0, 0.0, 0.0));
    assert_eq!(
        key(12.0 + (step * 0.5), 0.0, 0.0),
        key(12.0 + step, 0.0, 0.0)
    );
    let placement = GlyphPlacement::new(&Matrix::IDENTITY, &Matrix::IDENTITY).unwrap();
    let keys = [(1, true), (2, true), (1, false)]
        .map(|(outline, antialias)| GlyphKey::new(outline, &placement, antialias));
    assert!(keys[0] != keys[1] && keys[0] != keys[2]);
}

#[test]
fn a_run_without_fill_and_stroke_draws_nothing() {
    let draw = |fill: u32| {
        let mut file = File::full();
        // The outline follows the path of the file: a triangle of one em.
        file.put(PATH_VERBS, 1, Bytes(vec![0, 1, 1, 4, 0, 1, 1, 4]));
        let points = [0.0, 0.0, 9.0, 0.0, 9.0, 9.0, 0.0, 0.0, 1.0, 0.0, 1.0, 1.0];
        file.put(PATH_POINTS, 8, Bytes::new().f32(&points));
        let outline = Bytes::new().u32(1).u32(4).u32(4).u32(3).u32(3).u32(0);
        file.put(GLYPH_OUTLINES, 24, outline);
        file.streams(&[op(11).u32(0).u32(fill).u32(NONE).u32(NONE)], &[&[]]);
        let list = file.decode().unwrap();
        let mut scratch = Scratch::new();
        page::draw(&list, Matrix::IDENTITY, 64, &mut scratch, None, None).unwrap()
    };

    assert!(draw(NONE).iter().all(|&byte| byte == 0));
    assert!(draw(0).iter().any(|&byte| byte != 0));
}
