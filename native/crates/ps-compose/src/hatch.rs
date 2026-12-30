//! The tiles whose cells take whole pixels, as the managed `TileHatch` (FR-RAS-137).

use ps_dl::{Command, DisplayList};
use ps_geom::bounds::Rect;
use ps_geom::path::Segment;

use crate::executor::entry;

/// Whether a sub-list has nothing but filled paths with horizontal and vertical edges, as the pattern fills of presentations
/// and the hatch brushes of metafiles.
pub(crate) fn is_hatch(list: &DisplayList, sub_list: u32) -> bool {
    list.sub_list_commands(sub_list)
        .is_some_and(|mut commands| {
            commands.all(|command| match command {
                Command::FillPath { path, .. } => {
                    entry(&list.paths, path).is_some_and(|path| has_cells(list.segments(path)))
                }
                _ => false,
            })
        })
}

/// The cells of a hatch along each axis.
const CELLS: u32 = 8;

/// The width and the height in pixels of the tile that a hatch is drawn in before it is scaled, 8 pixels for each cell.
pub(crate) const SIDE: u32 = 64;

/// The width and the height in points of the tile of a pattern fill of a presentation: 8 cells of 0.75.
const PATTERN_SIZE: f32 = 6.0;

/// Whether a hatch of this size is scaled from a tile of [`SIDE`] pixels, as PowerPoint does it: it is the tile of a pattern fill of a
/// presentation, and its cells are larger than a pixel and smaller than 8. No other hatch was measured.
pub(crate) fn is_scaled(
    list: &DisplayList,
    sub_list: u32,
    rect: &Rect,
    [width, height]: [u32; 2],
) -> bool {
    let sizes = CELLS + 1..SIDE;
    [rect.x, rect.y, rect.width, rect.height] == [0.0, 0.0, PATTERN_SIZE, PATTERN_SIZE]
        && sizes.contains(&width)
        && sizes.contains(&height)
        && is_hatch(list, sub_list)
        && list
            .sub_list_commands(sub_list)
            .is_some_and(|mut commands| {
                commands.all(|command| match command {
                    Command::FillPath { path, .. } => {
                        entry(&list.paths, path).is_some_and(|path| {
                            list.segments(path).all(|segment| is_on_grid(segment, rect))
                        })
                    }
                    _ => false,
                })
            })
}

/// Whether a point lies on a corner of the cells.
fn is_on_grid(segment: Segment, rect: &Rect) -> bool {
    let is_whole = |value: f32, from: f32, size: f32| {
        let cells = (f64::from(value) - f64::from(from)) * f64::from(CELLS) / f64::from(size);
        (cells - cells.round()).abs() < 1e-3
    };
    match segment {
        Segment::MoveTo([x, y]) | Segment::LineTo([x, y]) => {
            is_whole(x, rect.x, rect.width) && is_whole(y, rect.y, rect.height)
        }
        _ => true,
    }
}

fn has_cells(segments: impl Iterator<Item = Segment>) -> bool {
    let mut last = None;
    for segment in segments {
        match segment {
            Segment::MoveTo(point) => last = Some(point),
            Segment::LineTo(point) => {
                if last.is_some_and(|last| point[0] != last[0] && point[1] != last[1]) {
                    return false;
                }
                last = Some(point);
            }
            Segment::Close => {}
            Segment::QuadTo(..) | Segment::CubicTo(..) => return false,
        }
    }
    true
}
