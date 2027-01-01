//! Pages that the threads draw in parts (NFR-NAT-002): what a call answers and draws does not depend on the threads, also when the page
//! had other pixels before or the memory is not enough.
#![allow(
    clippy::unwrap_used,
    clippy::indexing_slicing,
    reason = "a helper of a test fails the test"
)]
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]

mod page;

use page::Eager;
use ps_compose::pool::{Pool, Threads};
use ps_compose::{ExecuteError, Execution, Scratch, execute};
use ps_dl::{DecodeLimits, DisplayList};
use ps_geom::matrix::Matrix;
use ps_raster::simd::Kernels;
use ps_raster::{Alone, Budget, Cancel, Crew, ImageRef, SurfaceMut};

const SIDE: u32 = 120;

fn lists() -> Vec<(String, DisplayList)> {
    let folder = concat!(env!("CARGO_MANIFEST_DIR"), "/../../../tests/fixtures/psdl/");
    let mut files: Vec<_> = std::fs::read_dir(folder)
        .unwrap()
        .map(|entry| entry.unwrap().path())
        .filter(|path| {
            path.extension()
                .is_some_and(|extension| extension == "psdl")
        })
        .collect();
    files.sort();
    files
        .iter()
        .step_by(if cfg!(miri) { 20 } else { 1 })
        .map(|path| {
            let list =
                ps_dl::decode(&std::fs::read(path).unwrap(), &DecodeLimits::default()).unwrap();
            (path.display().to_string(), list)
        })
        .collect()
}

/// Draws a page over the given pixels, as far as `budget` bytes allow.
fn draw(
    crew: &dyn Crew,
    list: &DisplayList,
    budget: u64,
    cancel: Cancel<'_>,
    pixels: &mut [u8],
) -> Result<(), ExecuteError> {
    let budget = Budget::new(budget);
    let mut target = SurfaceMut::from_slice(pixels, SIDE, SIDE).unwrap();
    let texture = [200; 8 * 8 * 4];
    let images = |_| ImageRef::from_slice(&texture, 8, 8);
    let scale = SIDE as f32 / list.page.width.max(list.page.height);
    let execution = Execution {
        list,
        outlines: &|_| None,
        images: &images,
        interpolation: None,
        transform: Matrix([scale, 0.0, 0.0, scale, 0.0, 0.0]),
        grid: [0; 2],
        antialias: true,
        skip_background: false,
        island: None,
        max_depth: 64,
        max_commands: 1 << 20,
        max_pixels: 1 << 28,
        max_layer_pixels: 1 << 28,
        max_effect_radius: 65_536.0,
        crew,
        budget: &budget,
        cancel,
    };
    let mut scratch = Scratch::new();
    let result = execute(&execution, &mut scratch, &mut target);
    scratch.release(&budget);
    assert_eq!(budget.used(), 0);
    result
}

/// Draws every list on one thread and on three, and compares.
fn same_on_three_threads(budget: u64, before: &dyn Fn(usize) -> u8) -> [usize; 2] {
    let mut pool = Pool::new(3);
    let threads = Eager(Threads::new(&mut pool, Kernels::best()));
    let mut counts = [0; 2];
    for (name, list) in lists() {
        let mut alone: Vec<u8> = (0..(SIDE * SIDE * 4) as usize).map(before).collect();
        let mut shared = alone.clone();
        let first = draw(&Alone, &list, budget, Cancel::NEVER, &mut alone);
        let second = draw(&threads, &list, budget, Cancel::NEVER, &mut shared);
        // The bytes that did not fit are those of the step at which it was noticed.
        let [kind, other] = [&first, &second].map(|result| {
            let text = format!("{result:?}");
            text.split(" {").next().map(str::to_owned)
        });
        assert_eq!(kind, other, "{name}");
        if first.is_ok() {
            assert!(alone == shared, "{name}: other pixels");
        }
        counts[usize::from(first.is_err())] += 1;
    }
    counts
}

#[test]
fn a_page_of_one_colour_gets_the_same_pixels() {
    let [drawn, _] = same_on_three_threads(1 << 30, &|_| 255);
    assert!(drawn > 0);
}

#[test]
fn a_page_with_other_pixels_keeps_them_where_nothing_is_drawn() {
    // The first rows are of one colour, so that some parts begin before another finds the difference.
    let before = |index: usize| {
        if index < (SIDE * 100 * 4) as usize || index % 4 == 3 {
            255
        } else {
            (index / 7 % 256) as u8
        }
    };
    let [drawn, _] = same_on_three_threads(1 << 30, &before);
    assert!(drawn > 0);
}

#[test]
fn a_page_that_is_too_much_for_several_threads_is_drawn_by_one() {
    let mut refused = 0;
    // With more than 16 MB the threads begin, and have too little in all but the last.
    let more = (16 << 20) + (1 << 20);
    let budgets = [1 << 10, 1 << 13, 1 << 15, 1 << 17, more, 2 * more, 8 * more];
    for budget in budgets {
        refused += same_on_three_threads(budget, &|_| 255)[1];
    }
    assert!(refused > 0, "no budget was too small");
}
