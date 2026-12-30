//! Gradients from a point to a path around it (spec 25 section 6.5, FR-RAS-134), as the managed `ShapeGradientFan`.
//!
//! t is the part of the way from the focus through a pixel center to where that ray leaves the path. In the triangle of the
//! focus and an edge it grows evenly from the focus to the edge. Only the edges that the ray leaves the path by count, and of
//! several the first one behind the pixel, which has the largest t of at most 1. Where no triangle lies, t is 1. The
//! operations and their order are those of the managed code.

use ps_geom::path::Edge;
use ps_raster::{Cancel, Cancelled, PixelBox};

use crate::lut::{LAST_INDEX, index_of};

/// A path with more tests than this for each pixel of its box gets the distances instead.
const MAX_WORK_PER_PIXEL: f64 = 64.0;

const NONE: u16 = u16::MAX;

/// An edge as seen from the focus.
#[derive(Debug, Clone, Copy)]
struct Triangle {
    a: [f64; 2],
    b: [f64; 2],
    /// Twice the area, with the sign of the way around the focus.
    cross: f64,
}

impl Triangle {
    fn new(edge: &Edge, [focus_x, focus_y]: [f64; 2]) -> Self {
        let [ax, ay] = edge.from.map(f64::from);
        let [bx, by] = edge.to.map(f64::from);
        let (ax, ay) = (ax - focus_x, ay - focus_y);
        let (bx, by) = (bx - focus_x, by - focus_y);
        Self {
            a: [ax, ay],
            b: [bx, by],
            cross: (ax * by) - (ay * bx),
        }
    }

    fn lowest(&self) -> f64 {
        self.a[1].min(self.b[1]).min(0.0)
    }

    fn highest(&self) -> f64 {
        self.a[1].max(self.b[1]).max(0.0)
    }

    /// Where a row crosses the triangle; a little more does no harm.
    fn span(&self, y: f64) -> [f64; 2] {
        let sides = [([0.0; 2], self.a), ([0.0; 2], self.b), (self.a, self.b)];
        let mut span = [f64::INFINITY, f64::NEG_INFINITY];
        for ([ax, ay], [bx, by]) in sides {
            if y < ay.min(by) || y > ay.max(by) {
                continue;
            }
            let (x, other) = if ay == by {
                (ax, bx)
            } else {
                let x = ax + ((bx - ax) * ((y - ay) / (by - ay)));
                (x, x)
            };
            span = [span[0].min(x.min(other)), span[1].max(x.max(other))];
        }
        span
    }

    /// The part of the way of a point in the triangle; `None` outside it and beyond the edge.
    fn part(&self, [px, py]: [f64; 2], direction: f64) -> Option<f64> {
        let ([ax, ay], [bx, by]) = (self.a, self.b);
        let is_inside =
            ((ax * py) - (ay * px)) * direction >= 0.0 && ((px * by) - (py * bx)) * direction > 0.0;
        if !is_inside {
            return None;
        }
        let part = ((px * (by - ay)) - (py * (bx - ax))) / self.cross;
        (part <= 1.0).then_some(part)
    }
}

/// 1 or -1 for the way around the path. `None` when it has none or takes too much work.
fn direction(edges: &[Edge], focus: [f64; 2], pixels: f64) -> Option<f64> {
    let (mut area, mut work) = (0.0, 0.0);
    for edge in edges {
        let triangle = Triangle::new(edge, focus);
        area += triangle.cross;
        work +=
            (triangle.cross.abs() / 2.0) + (4.0 * (triangle.highest() - triangle.lowest())) + 1.0;
    }
    let is_small = work <= MAX_WORK_PER_PIXEL * pixels;
    if !is_small {
        None
    } else if area > 0.0 {
        Some(1.0)
    } else if area < 0.0 {
        Some(-1.0)
    } else {
        None
    }
}

/// Writes the indices of the pixels of `window`, row after row. The edges, the focus and the window are in pixels of the box
/// of the path, which has `pixels` of them. `false` when the path has no direction or too many edges; nothing is written then.
pub fn write(
    edges: &[Edge],
    focus: [f64; 2],
    pixels: f64,
    window: &PixelBox,
    indices: &mut [u16],
    cancel: Cancel<'_>,
) -> Result<bool, Cancelled> {
    let Some(direction) = direction(edges, focus, pixels) else {
        return Ok(false);
    };
    let [focus_x, focus_y] = focus;
    let width = window.width().max(1);
    let (left, right) = (f64::from(window.left), f64::from(window.right));
    let (top, bottom) = (f64::from(window.top), f64::from(window.bottom));
    let cell = |value: f64, from: f64| (value - from) as usize;
    indices.fill(NONE);
    for (number, edge) in (0_u32..).zip(edges) {
        cancel.check_row(number)?;
        let triangle = Triangle::new(edge, focus);
        let is_exit = triangle.cross * direction > 0.0;
        if !is_exit {
            continue;
        }
        let first_row = (focus_y + triangle.lowest() - 0.5).ceil().max(top);
        let last_row = (focus_y + triangle.highest() - 0.5)
            .floor()
            .min(bottom - 1.0);
        if first_row > last_row {
            continue;
        }
        let rows = indices
            .chunks_mut(width)
            .take(cell(last_row, top) + 1)
            .enumerate()
            .skip(cell(first_row, top));
        for (row, entries) in rows {
            let y = top + (row as f64) + 0.5 - focus_y;
            let [from, to] = triangle.span(y);
            let first = ((focus_x + from - 0.5).floor() - 1.0).max(left);
            let last = ((focus_x + to - 0.5).ceil() + 1.0).min(right - 1.0);
            if first > last {
                continue;
            }
            let entries = entries
                .iter_mut()
                .take(cell(last, left) + 1)
                .enumerate()
                .skip(cell(first, left));
            for (column, entry) in entries {
                let x = left + (column as f64) + 0.5 - focus_x;
                if let Some(part) = triangle.part([x, y], direction) {
                    let index = index_of(part as f32);
                    *entry = if *entry == NONE {
                        index
                    } else {
                        index.max(*entry)
                    };
                }
            }
        }
    }
    // The pixel at the focus has no ray.
    for (row, entries) in indices.chunks_mut(width).enumerate() {
        for (column, entry) in entries.iter_mut().enumerate() {
            if *entry == NONE {
                let is_focus =
                    left + (column as f64) + 0.5 == focus_x && top + (row as f64) + 0.5 == focus_y;
                *entry = if is_focus { 0 } else { LAST_INDEX };
            }
        }
    }
    Ok(true)
}
