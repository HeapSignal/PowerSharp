//! The pages of a kernel fixture: lines with a display list in its binary form and the checksum of the managed pixels.

use ps_compose::Scratch;
use ps_dl::DecodeLimits;
use ps_geom::matrix::Matrix;

use crate::kernels::{cases, fixture, sum_pixels};
use crate::page::draw;

/// The side of the pages in pixels.
const SIDE: u32 = 48;

/// Draws the pages of the lines that begin with `kind` and compares the checksums; the number of pages.
///
/// Miri draws only the first `under_miri` pages, because it takes a thousand times as long.
///
/// It draws the last of them as it is, which is the one with the largest radius where the pages differ in it, and the others at a
/// quarter of the size with all that is on them. Such a page has no checksum, but `draw` compares three threads with one there too.
pub fn check(file: &str, kind: &str, under_miri: usize) -> usize {
    let text = fixture(file);
    let mut scratch = Scratch::new();
    let mut failures = Vec::new();
    let mut visible = 0;
    let pages = cases(&text, kind);
    let drawn = if cfg!(miri) { under_miri } else { usize::MAX };
    let drawn = drawn.min(pages.len());
    for (index, (fields, expected)) in pages.iter().take(drawn).enumerate() {
        let digits = fields[1].as_bytes();
        let bytes: Vec<u8> = digits
            .chunks(2)
            .map(|pair| u8::from_str_radix(core::str::from_utf8(pair).unwrap(), 16).unwrap())
            .collect();
        let list = ps_dl::decode(&bytes, &DecodeLimits::default()).unwrap();
        let is_small = cfg!(miri) && index + 1 < drawn;
        let (side, scale) = if is_small {
            (SIDE / 4, 0.25)
        } else {
            (SIDE, 1.0)
        };
        let transform = Matrix([scale, 0.0, 0.0, scale, 0.0, 0.0]);
        let pixels = draw(&list, transform, side, &mut scratch, None, None).unwrap();
        visible += usize::from(pixels.iter().any(|&value| value != 0));
        if !is_small && sum_pixels(&pixels) != *expected {
            failures.push(fields[0]);
        }
    }
    assert!(
        failures.is_empty(),
        "{} pages differ: {failures:?}",
        failures.len()
    );
    // Some pages have an operator that clears them.
    assert!(
        2 * visible > drawn,
        "{visible} of {drawn} pages have pixels"
    );
    pages.len()
}
