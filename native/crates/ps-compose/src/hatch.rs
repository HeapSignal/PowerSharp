//! The tiles whose cells take whole pixels, as the managed `TileHatch` (FR-RAS-137).

use ps_dl::{Command, DisplayList};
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
