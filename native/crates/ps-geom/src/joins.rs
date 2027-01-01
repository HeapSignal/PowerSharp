//! What a stroke does at a vertex of its centerline, and which vertices are corners, as the managed `StrokeJoins` and
//! `StrokeCorners`. The order of the operations is that of the managed code: the results are compared bit for bit.

use crate::budget::{Budget, BudgetError};
use crate::buffer::Buffer;
use crate::path::{Point, Segment};
use crate::stroke::{Geometry, LineJoin, OutlineSink, SEGMENTS_PER_POLL, StrokeError, Work};

/// A direction or a point in `f64`.
pub(crate) type Vector = [f64; 2];

/// An arc of at most 90 degrees has at most 2^12 chords.
const MAX_ARC_DEPTH: u32 = 12;

/// Arcs of fewer halvings are not looked at: their points cost less than the look.
const LEAST_DEPTH: u32 = 3;

/// The reciprocals of the errors in [`rounds_alike`], `2^46` and `2^49`.
const MIDDLE_ERROR: f64 = (1_u64 << 46) as f64;
const SUM_ERROR: f64 = (1_u64 << 49) as f64;

/// A segment of the centerline: its unit direction and its length.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Line {
    pub(crate) direction: Vector,
    pub(crate) length: f64,
}

impl Line {
    /// The line between two different points.
    pub(crate) fn new(from: Point, to: Point) -> Self {
        let ([x0, y0], [x1, y1]) = (from.map(f64::from), to.map(f64::from));
        let (x, y) = (x1 - x0, y1 - y0);
        let length = ((x * x) + (y * y)).sqrt();
        Self {
            direction: [x / length, y / length],
            length,
        }
    }
}

fn normalize(x: f64, y: f64) -> Vector {
    let length = ((x * x) + (y * y)).sqrt();
    [x / length, y / length]
}

/// The left side of the way from one line to the next around a vertex.
pub(crate) fn vertex(
    sink: &mut OutlineSink<'_>,
    vertex: Point,
    before: &Line,
    after: &Line,
    is_corner: bool,
    geometry: &Geometry,
) -> Result<(), StrokeError> {
    let h = geometry.half_width;
    let center @ [x, y] = vertex.map(f64::from);
    let ([d0x, d0y], [d1x, d1y]) = (before.direction, after.direction);
    let ([n0x, n0y], [n1x, n1y]) = ([-d0y, d0x], [-d1y, d1x]);
    let cosine = (d0x * d1x) + (d0y * d1y);
    let sine = (d0x * d1y) - (d0y * d1x);
    let one_plus_cosine = 1.0 + cosine;
    let start = [x + (n0x * h), y + (n0y * h)];
    let end = [x + (n1x * h), y + (n1y * h)];
    // Where the two offset lines meet.
    let meeting = || {
        let k = h / one_plus_cosine;
        [x + ((n0x + n1x) * k), y + ((n0y + n1y) * k)]
    };
    if sine < 0.0 || (sine == 0.0 && cosine < 0.0) {
        // The outer side has the join; between the lines of a curve it is round.
        sink.add(start)?;
        match geometry.join {
            _ if !is_corner => round(sink, center, before, after, cosine, geometry)?,
            LineJoin::Round => round(sink, center, before, after, cosine, geometry)?,
            LineJoin::Miter if one_plus_cosine * geometry.miter_limit_squared >= 2.0 => {
                sink.add(meeting())?;
            }
            LineJoin::Miter | LineJoin::Bevel => {}
        }
        return sink.add(end);
    }
    if one_plus_cosine > 0.0 {
        let reach = h * sine;
        let overshoot = if one_plus_cosine < 1.0 {
            reach / one_plus_cosine
        } else {
            reach
        };
        if overshoot <= before.length && overshoot <= after.length {
            return sink.add(meeting());
        }
    }
    // The offset lines do not meet: the outline goes through the vertex.
    sink.add(start)?;
    sink.add(center)?;
    sink.add(end)
}

fn round(
    sink: &mut OutlineSink<'_>,
    center: Vector,
    before: &Line,
    after: &Line,
    cosine: f64,
    geometry: &Geometry,
) -> Result<(), StrokeError> {
    let ([d0x, d0y], [d1x, d1y]) = (before.direction, after.direction);
    let (n0, n1) = ([-d0y, d0x], [-d1y, d1x]);
    if cosine >= 0.0 {
        return arc(sink, center, n0, n1, geometry);
    }
    // More than 90 degrees: in two parts. The difference is well defined for a reversal too.
    let middle = normalize(d0x - d1x, d0y - d1y);
    arc(sink, center, n0, middle, geometry)?;
    arc(sink, center, middle, n1, geometry)
}

/// The points of an arc of at most 90 degrees after its first one.
pub(crate) fn arc(
    sink: &mut OutlineSink<'_>,
    center: Vector,
    from @ [x0, y0]: Vector,
    to @ [x1, y1]: Vector,
    geometry: &Geometry,
) -> Result<(), StrokeError> {
    let radius = geometry.half_width;
    let mut cosine = (x0 * x1) + (y0 * y1);
    if cosine > 1.0 {
        cosine = 1.0;
    }
    let mut depth = 0;
    while depth < MAX_ARC_DEPTH {
        let half = ((1.0 + cosine) * 0.5).sqrt();
        // Not true for a NaN either.
        if radius * (1.0 - half) > geometry.tolerance {
            cosine = half;
            depth += 1;
        } else {
            break;
        }
    }
    subdivide(sink, center, radius, from, to, depth)
}

/// Whether `center + radius * u` rounds to the same `f32` for each component `u` that an arc has between `a` and `b`.
///
/// Halving an arc gives points whose components are up to `2^-46` outside the two ends: a middle is off by at most six units
/// of `2^-53`, which adds up over [`MAX_ARC_DEPTH`] halvings, and the ends are of length 1 within as much. The sum and the
/// product round once each, here and there. Conversion to `f32` keeps the order, so what lies between two numbers with the same
/// bits has these bits too.
fn rounds_alike(center: f64, radius: f64, a: f64, b: f64) -> bool {
    let (low, high) = if a < b { (a, b) } else { (b, a) };
    let margin = (radius / MIDDLE_ERROR) + ((center.abs() + radius) / SUM_ERROR);
    let low = ((center + (low * radius)) - margin) as f32;
    let high = ((center + (high * radius)) + margin) as f32;
    low.to_bits() == high.to_bits()
}

/// Whether all points of an arc are the same `f32` point. Where neither component changes its sign, both go one way from one
/// end to the other.
fn is_one_point([cx, cy]: Vector, radius: f64, [x0, y0]: Vector, [x1, y1]: Vector) -> bool {
    x0 * x1 > 0.0
        && y0 * y1 > 0.0
        && rounds_alike(cx, radius, x0, x1)
        && rounds_alike(cy, radius, y0, y1)
}

/// Halves an arc `depth` times, but not where all its points are the same; the recursion is at most [`MAX_ARC_DEPTH`] deep.
fn subdivide(
    sink: &mut OutlineSink<'_>,
    center @ [cx, cy]: Vector,
    radius: f64,
    from @ [x0, y0]: Vector,
    to @ [x1, y1]: Vector,
    depth: u32,
) -> Result<(), StrokeError> {
    if depth == 0 || (depth >= LEAST_DEPTH && is_one_point(center, radius, from, to)) {
        return sink.add([cx + (x1 * radius), cy + (y1 * radius)]);
    }
    let depth = depth - 1;
    let middle = normalize(x0 + x1, y0 + y1);
    subdivide(sink, center, radius, from, middle, depth)?;
    subdivide(sink, center, radius, middle, to, depth)
}

/// The points where the segments of a path meet at an angle, as sorted bit patterns.
#[derive(Debug, Default)]
pub(crate) struct Corners {
    keys: Buffer<u64>,
}

fn key([x, y]: Point) -> u64 {
    u64::from(x.to_bits()) << 32 | u64::from(y.to_bits())
}

/// The first of two points that is not the anchor.
fn toward(anchor: Point, candidate: Point, fallback: Point) -> Point {
    if candidate == anchor {
        fallback
    } else {
        candidate
    }
}

/// The vector between two points; the difference of two `f32` values is exact.
fn difference(to: Point, from: Point) -> Vector {
    let ([x1, y1], [x0, y0]) = (to.map(f64::from), from.map(f64::from));
    [x1 - x0, y1 - y0]
}

/// The tangents of the subpath that is being read.
struct Tangents<'a> {
    keys: &'a mut Buffer<u64>,
    budget: &'a Budget,
    geometry: &'a Geometry,
    incoming: Option<Vector>,
    first: Option<Vector>,
}

impl Tangents<'_> {
    /// A segment whose tangent at the start points to `start_toward` and at the end comes from `end_from`. One that does
    /// not move is skipped.
    fn segment(
        &mut self,
        start: Point,
        start_toward: Point,
        end: Point,
        end_from: Point,
    ) -> Result<(), BudgetError> {
        if start_toward == start {
            return Ok(());
        }
        let outgoing = difference(start_toward, start);
        match self.incoming {
            Some(incoming) => self.meet(start, incoming, outgoing)?,
            None => self.first = Some(outgoing),
        }
        self.incoming = Some(difference(end, end_from));
        Ok(())
    }

    fn close(&mut self, start: Point) -> Result<(), BudgetError> {
        match (self.incoming, self.first) {
            (Some(incoming), Some(first)) => self.meet(start, incoming, first),
            _ => Ok(()),
        }
    }

    /// Notes the point unless a miter over the angle of the tangents stays within the tolerance of a round join.
    fn meet(&mut self, point: Point, a: Vector, b: Vector) -> Result<(), BudgetError> {
        let ([ax, ay], [bx, by]) = (a, b);
        let length_a = ((ax * ax) + (ay * ay)).sqrt();
        let length_b = ((bx * bx) + (by * by)).sqrt();
        let cosine = ((ax * bx) + (ay * by)) / (length_a * length_b);
        let is_smooth = cosine > 0.0 && {
            let cosine = if cosine > 1.0 { 1.0 } else { cosine };
            let half = ((1.0 + cosine) * 0.5).sqrt();
            let excess = self.geometry.half_width * ((1.0 / half) - 1.0);
            excess <= self.geometry.tolerance
        };
        if is_smooth {
            Ok(())
        } else {
            self.keys.push(self.budget, key(point))
        }
    }
}

impl Corners {
    pub(crate) fn release(&mut self, budget: &Budget) {
        self.keys.release(budget);
    }

    /// Whether a vertex of the flattened path is a corner of the path.
    pub(crate) fn contains(&self, vertex: Point) -> bool {
        self.keys.binary_search(&key(vertex)).is_ok()
    }

    /// Finds the corners of a path.
    pub(crate) fn collect(
        &mut self,
        path: impl IntoIterator<Item = Segment>,
        geometry: &Geometry,
        work: &Work<'_>,
    ) -> Result<(), StrokeError> {
        let budget = work.budget();
        self.keys.clear();
        let mut tangents = Tangents {
            keys: &mut self.keys,
            budget,
            geometry,
            incoming: None,
            first: None,
        };
        let mut start = None;
        let mut current = [0.0; 2];
        for (index, segment) in path.into_iter().enumerate() {
            if index.is_multiple_of(SEGMENTS_PER_POLL) {
                work.check(0)?;
            }
            if let Segment::MoveTo(point) = segment {
                (tangents.incoming, tangents.first) = (None, None);
                start = Some(point);
                current = point;
                continue;
            }
            let Some(first) = start else {
                continue;
            };
            match segment {
                Segment::MoveTo(_) => {}
                Segment::LineTo(end) => {
                    tangents.segment(current, end, end, current)?;
                    current = end;
                }
                Segment::QuadTo(p1, end) => {
                    let (out, back) = (toward(current, p1, end), toward(end, p1, current));
                    tangents.segment(current, out, end, back)?;
                    current = end;
                }
                Segment::CubicTo(p1, p2, end) => {
                    let out = toward(current, p1, toward(current, p2, end));
                    let back = toward(end, p2, toward(end, p1, current));
                    tangents.segment(current, out, end, back)?;
                    current = end;
                }
                Segment::Close => {
                    tangents.segment(current, first, first, current)?;
                    tangents.close(first)?;
                    start = None;
                }
            }
        }
        self.keys.sort_unstable();
        Ok(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::math::{cos, pow, sin};
    use crate::stroke::{LineCap, Outline, StrokeStyle};

    /// The points of an arc halved `depth` times, as `f32` bits and without repeated ones.
    fn halved(
        kept: &mut Vec<[u32; 2]>,
        center @ [cx, cy]: Vector,
        radius: f64,
        from @ [x0, y0]: Vector,
        to @ [x1, y1]: Vector,
        depth: u32,
    ) {
        if depth == 0 {
            let point =
                [cx + (x1 * radius), cy + (y1 * radius)].map(|value| (value as f32).to_bits());
            if kept.last() != Some(&point) {
                kept.push(point);
            }
            return;
        }
        let middle = normalize(x0 + x1, y0 + y1);
        halved(kept, center, radius, from, middle, depth - 1);
        halved(kept, center, radius, middle, to, depth - 1);
    }

    /// Numbers of a linear congruential generator.
    struct Numbers(u64);

    impl Numbers {
        /// From 0 to below 1.
        fn unit(&mut self) -> f64 {
            self.0 = self
                .0
                .wrapping_mul(6_364_136_223_846_793_005)
                .wrapping_add(1_442_695_040_888_963_407);
            (self.0 >> 11) as f64 / (1_u64 << 53) as f64
        }

        /// From `10^low` to `10^high`, each power of ten as often.
        fn power(&mut self, low: f64, high: f64) -> f64 {
            pow(10.0, low + (self.unit() * (high - low)))
        }
    }

    #[test]
    fn an_arc_keeps_the_points_of_all_its_halvings() {
        let arcs = if cfg!(miri) { 20 } else { 60_000 };
        let mut numbers = Numbers(7);
        let (mut shortened, mut whole) = (0, 0);
        for index in 0..arcs {
            let angle = match index % 4 {
                // At an axis, where a component turns back.
                0 => (numbers.unit() * 4.0).floor() * core::f64::consts::FRAC_PI_2,
                _ => numbers.unit() * core::f64::consts::TAU,
            };
            let turn =
                (core::f64::consts::FRAC_PI_2 * numbers.unit()).min(numbers.power(-16.0, 0.0));
            let start = angle - (turn * if index % 8 < 4 { 0.0 } else { numbers.unit() });
            let unit = |angle: f64| normalize(cos(angle), sin(angle));
            let (from, to) = (unit(start), unit(start + turn));
            let radius = numbers.power(-12.0, 16.0);
            let mut coordinate = || match index % 5 {
                0 => 0.0,
                // At the border between two roundings.
                1 => {
                    f64::from(numbers.power(-6.0, 6.0) as f32)
                        * (1.0 + (1.0 / f64::from(1_u32 << 25)))
                }
                _ => f64::from(
                    (numbers.power(-6.0, 12.0) * if numbers.unit() < 0.5 { -1.0 } else { 1.0 })
                        as f32,
                ),
            };
            let center = [coordinate(), coordinate()];
            let depth = 1 + (numbers.unit() * f64::from(MAX_ARC_DEPTH)) as u32;
            let mut expected = Vec::new();
            halved(&mut expected, center, radius, from, to, depth);

            let (mut outline, budget) = (Outline::new(), Budget::new(1 << 24));
            let mut sink = OutlineSink::new(&mut outline, (&budget).into());
            subdivide(&mut sink, center, radius, from, to, depth).unwrap();
            let added = sink.added();

            let points: Vec<[u32; 2]> = outline
                .points()
                .iter()
                .map(|point| point.map(f32::to_bits))
                .collect();
            assert_eq!(
                points, expected,
                "{index}: {center:?} {radius} {from:?} {to:?} {depth}"
            );
            if added < 1 << depth {
                shortened += 1;
            } else {
                whole += 1;
            }
        }

        // Both kinds are there.
        assert!(
            cfg!(miri) || (shortened > arcs / 10 && whole > arcs / 10),
            "{shortened} {whole}"
        );
    }

    #[test]
    fn the_points_a_join_makes_are_bounded_by_those_it_keeps() {
        let style = StrokeStyle {
            width: 0.05,
            join: LineJoin::Round,
            cap: LineCap::Flat,
            miter_limit: 4.0,
        };
        for tolerance in [1e-3_f32, 1e-9, 1e-15, 1e-20] {
            let (mut outline, budget) = (Outline::new(), Budget::new(1 << 24));
            let geometry = Geometry::new(&style, tolerance);
            let mut sink = OutlineSink::new(&mut outline, (&budget).into());
            let (before, after) = (
                Line::new([0.0, 0.0], [30.0, 40.0]),
                Line::new([30.0, 40.0], [60.0, 79.0]),
            );

            vertex(&mut sink, [30.0, 40.0], &before, &after, false, &geometry).unwrap();

            let (added, kept) = (sink.added(), outline.points().len() as u64);
            // At most two arcs of four points on each side of a kept one, and those at the axes.
            assert!(
                added <= (16 * kept) + 20,
                "{tolerance}: {added} points for {kept}"
            );
        }
    }
}
