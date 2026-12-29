//! Large image tiles of a pattern of which a small surface shows a part (FR-NAT-067): the part has the pixels of the tile that is drawn
//! whole.
#![allow(
    clippy::unwrap_used,
    clippy::indexing_slicing,
    reason = "a helper of a test fails the test"
)]
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]

mod page;

use page::draw_with;
use ps_compose::Scratch;
use ps_dl::{
    DecodeLimits, DisplayList, Paint, PaintSource, Path, Range, Rect, StreamRange, Tile, Verb,
};
use ps_geom::matrix::Matrix;
use ps_raster::{Alone, ImageRef};

/// The pixels of a tile: more than those that are always drawn whole.
const TILE: f32 = 1_100.0;

/// The side of the page in pixels.
const SIDE: u32 = 1_200;

/// The parts of the page that are drawn alone. The tile begins at (130, 90), so the last three go over its ends.
const WINDOWS: [[u32; 4]; 5] = [
    [700, 500, 100, 120],
    [131, 91, 199, 109],
    [60, 400, 200, 70],
    [500, 40, 80, 150],
    [100, 40, 80, 150],
];

fn golden(name: &str) -> DisplayList {
    let folder = concat!(env!("CARGO_MANIFEST_DIR"), "/../../../tests/fixtures/psdl/");
    let bytes = std::fs::read(format!("{folder}{name}.psdl")).unwrap();
    ps_dl::decode(&bytes, &DecodeLimits::default()).unwrap()
}

/// A page that is filled with a pattern, whose tile is the first image of a golden file.
fn tiled(name: &str, flip: f32) -> DisplayList {
    let mut list = golden(name);
    let rect: Rect = [0.0, 0.0, list.page.width, list.page.height];
    list.page.background = None;
    let tile = Tile::Image(0);
    let (scale_x, scale_y) = (TILE / rect[2] * flip, TILE / rect[3]);
    list.paints.push(Paint {
        transform: [scale_x, 0.0, 0.0, scale_y, 130.0, 90.0],
        source: PaintSource::Pattern { tile, rect },
    });
    list.counts.paints += 1;
    let path = Path {
        verbs: Range {
            first: list.verbs.len() as u32,
            count: 5,
        },
        points: Range {
            first: list.points.len() as u32,
            count: 4,
        },
    };
    let lines = [Verb::LineTo; 3];
    list.verbs.push(Verb::MoveTo);
    list.verbs.extend(lines);
    list.verbs.push(Verb::Close);
    let side = SIDE as f32;
    let corners = [[0.0, 0.0], [side, 0.0], [side, side], [0.0, side]];
    list.points.extend(corners);
    list.paths.push(path);
    list.counts.paths += 1;

    let first = list.commands.len() as u32;
    list.commands.push(8);
    list.commands.extend((list.counts.paths - 1).to_le_bytes());
    list.commands.extend((list.counts.paints - 1).to_le_bytes());
    list.commands.push(0);
    list.page.stream = StreamRange {
        bytes: Range { first, count: 10 },
        commands: 1,
    };
    list
}

/// Draws parts of the page alone and compares them with the page that is drawn whole; the number of rows with pixels.
fn check(name: &str, flip: f32) -> usize {
    let list = tiled(name, flip);
    let texture = [128; 4 * 4 * 4];
    let image = ImageRef::from_slice(&texture, 4, 4);
    let mut scratch = Scratch::new();
    let mut draw = |[left, top, width, height]: [u32; 4]| {
        let transform = Matrix([1.0, 0.0, 0.0, 1.0, -(left as f32), -(top as f32)]);
        let size = [width, height];
        draw_with(&Alone, &list, transform, size, &mut scratch, image, None).unwrap()
    };
    // Miri takes a thousand times as long, so it draws a small part and compares nothing.
    if cfg!(miri) {
        draw([130, 90, 8, 8]);
        return 1;
    }
    let whole = draw([0, 0, SIDE, SIDE]);
    let mut seen = 0;
    for window in WINDOWS {
        let [left, top, width, _] = window;
        let part = draw(window);
        for (y, row) in part.chunks((width * 4) as usize).enumerate() {
            let first = ((top + y as u32) * SIDE + left) as usize * 4;
            let expected = &whole[first..first + row.len()];
            assert!(row == expected, "{name} {window:?} row {y}");
            seen += usize::from(row.iter().any(|&value| value != 0));
        }
    }
    seen
}

#[test]
fn a_part_of_a_large_tile_has_the_pixels_of_the_whole() {
    for flip in [1.0, -1.0] {
        assert!(check("paint-pattern-image", flip) > 0, "nothing is drawn");
    }
}
