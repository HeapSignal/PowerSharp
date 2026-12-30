//! Repeated tiles (FR-RAS-137, T26.07.05), as the managed `PatternShader` and `PatternTileRenderer`.
//!
//! A tile is drawn once onto a surface of whole pixels. Under a transform without rotation the surface repeats pixel by
//! pixel, so nothing is sampled and no seam shows; under every other transform it is sampled bilinearly, wrapping at its ends.
//! So is a tile without rotation that is no hatch and whose copies would leave their places, see [`Layout::at_exact_places`].
//!
//! A [`Part`] says which pixels of a tile a surface shows, so that a large tile need not be drawn whole.

use ps_geom::bounds::Rect;
use ps_geom::matrix::Matrix;
use ps_image::bilinear;
use ps_raster::simd::Kernels;
use ps_raster::{Cancel, Cancelled, ImageRef, PixelBox, Shader, SurfaceMut};

use crate::space::PaintSpace;

/// How large the rotated entries of a matrix may be, compared to the others, for a tile that repeats pixel by pixel.
const ALIGNED_TOLERANCE: f32 = 1e-6;

/// The most pixels of a tile that the core draws. The managed backend draws parts of larger tiles, or draws them smaller and
/// reports it.
pub const MAX_TILE_PIXELS: u64 = 1 << 24;

/// The surface of a tile.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct Layout {
    /// The columns, at least 1.
    pub width: u32,
    /// The rows, at least 1.
    pub height: u32,
    /// Whether the columns are in the opposite order.
    pub flip_x: bool,
    /// Whether the rows are.
    pub flip_y: bool,
    /// The column and the row of the first pixel of a tile, when the surface repeats pixel by pixel.
    phase: Option<[i32; 2]>,
    /// Whether whole pixels move the copies by more than half a pixel over a thousand pixels.
    drifts: bool,
    rect: Rect,
    space: PaintSpace,
}

/// The columns or the rows of a tile that are read: from the first of each pair to the one before the second. The second pair, which begins
/// at 0, is empty unless the pixels go over the end of the tile.
type Ranges = [[u32; 2]; 2];

/// The pixels of a tile that something reads: each of the columns in each of the rows.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Part {
    columns: Ranges,
    rows: Ranges,
}

/// `count` places of a tile that has `side` of them, from the place `first` on.
fn wrapped(first: i64, count: i64, side: u32) -> Ranges {
    let period = i64::from(side.max(1));
    if count >= period {
        return [[0, side], [0, 0]];
    }
    let first = first.rem_euclid(period);
    let end = first + count.max(0);
    let place = |value: i64| u32::try_from(value).unwrap_or(side);
    [
        [place(first), place(end.min(period))],
        [0, place((end - period).max(0))],
    ]
}

impl Part {
    /// The pixels, which are in boxes that do not overlap.
    pub fn boxes(&self) -> impl Iterator<Item = PixelBox> {
        let columns = self.columns;
        let place = |value: u32| i32::try_from(value).unwrap_or(i32::MAX);
        self.rows
            .into_iter()
            .flat_map(move |[top, bottom]| {
                columns.map(|[left, right]| PixelBox {
                    left: place(left),
                    top: place(top),
                    right: place(right),
                    bottom: place(bottom),
                })
            })
            .filter(|pixels| !pixels.is_empty())
    }

    /// The number of pixels.
    #[must_use]
    pub fn pixels(&self) -> u64 {
        let count = |ranges: Ranges| -> u64 {
            let lengths = ranges.map(|[start, end]| u64::from(end.saturating_sub(start)));
            lengths.into_iter().sum()
        };
        count(self.columns) * count(self.rows)
    }
}

/// Whole pixels, halves up, at least 1; the cast saturates.
fn whole(extent: f64) -> u32 {
    if extent >= f64::from(i32::MAX) - 1.0 {
        return i32::MAX as u32;
    }
    (extent + 0.5).floor().max(1.0) as u32
}

fn length(x: f32, y: f32) -> f64 {
    let (x, y) = (f64::from(x), f64::from(y));
    ((x * x) + (y * y)).sqrt()
}

/// An edge rounded to a whole pixel, halves up, and reduced to 0 up to the period.
fn phase(edge: f64, period: u32) -> i32 {
    let period = f64::from(period);
    let rest = (edge + 0.5).floor() % period;
    (if rest < 0.0 { rest + period } else { rest }) as i32
}

impl Layout {
    /// The surface for the tile rectangle of a pattern.
    #[must_use]
    pub fn new(rect: &Rect, space: PaintSpace) -> Self {
        let [m11, m12, m21, m22, dx, dy] = space.to_device().0;
        let is_aligned = m12.abs() <= ALIGNED_TOLERANCE * m11.abs()
            && m21.abs() <= ALIGNED_TOLERANCE * m22.abs();
        let [scale_x, scale_y] = if is_aligned {
            [f64::from(m11).abs(), f64::from(m22).abs()]
        } else {
            [length(m11, m12), length(m21, m22)]
        };
        let extents = [
            f64::from(rect.width) * scale_x,
            f64::from(rect.height) * scale_y,
        ];
        let [width, height] = extents.map(whole);
        let drifts = is_aligned
            && [(extents[0], width), (extents[1], height)]
                .into_iter()
                .any(|(extent, size)| (extent - f64::from(size)).abs() * 2000.0 > f64::from(size));
        let (flip_x, flip_y) = (is_aligned && m11 < 0.0, is_aligned && m22 < 0.0);
        let phase = is_aligned.then(|| {
            let [m11, m12, m21, m22, dx, dy] = [m11, m12, m21, m22, dx, dy].map(f64::from);
            let (x, y) = (f64::from(rect.x), f64::from(rect.y));
            let (origin_x, origin_y) = ((x * m11) + (y * m21) + dx, (x * m12) + (y * m22) + dy);
            // The origin of a mirrored axis is at the far end of the tile.
            let edge = |origin: f64, size: u32, flip: bool| {
                if flip {
                    origin - f64::from(size)
                } else {
                    origin
                }
            };
            [
                phase(edge(origin_x, width, flip_x), width),
                phase(edge(origin_y, height, flip_y), height),
            ]
        });
        Self {
            width,
            height,
            flip_x,
            flip_y,
            phase,
            drifts,
            rect: *rect,
            space,
        }
    }

    /// Whether copies at whole pixels leave their places: 17 pixels for a tile of 17.2 are a tile less after 86 repeats.
    #[must_use]
    pub const fn drifts(&self) -> bool {
        self.drifts
    }

    /// The layout that samples the tile as under a rotation, which keeps the copies at their exact places.
    #[must_use]
    pub const fn at_exact_places(self) -> Self {
        Self {
            flip_x: false,
            flip_y: false,
            phase: None,
            drifts: false,
            ..self
        }
    }

    /// The number of pixels.
    #[must_use]
    pub const fn pixels(&self) -> u64 {
        self.width as u64 * self.height as u64
    }

    /// All pixels of the tile.
    #[must_use]
    pub const fn whole(&self) -> Part {
        Part {
            columns: [[0, self.width], [0, 0]],
            rows: [[0, self.height], [0, 0]],
        }
    }

    /// The pixels of the tile that [`PatternShader`] reads for a box of the surface that is drawn on, and maybe a few more.
    #[must_use]
    pub fn read_for(&self, pixels: &PixelBox) -> Part {
        if pixels.is_empty() {
            return self.whole();
        }
        if let Some([phase_x, phase_y]) = self.phase {
            let range = |start: i32, end: i32, phase: i32, side: u32| {
                let (start, end) = (i64::from(start), i64::from(end));
                wrapped(start - i64::from(phase), end - start, side)
            };
            return Part {
                columns: range(pixels.left, pixels.right, phase_x, self.width),
                rows: range(pixels.top, pixels.bottom, phase_y, self.height),
            };
        }
        // The numbers of the shader at 64 bits. They are linear, so the corners have the ends.
        let [m11, m12, m21, m22, dx, dy] = self.space.matrix().0.map(f64::from);
        let (left, right) = (f64::from(pixels.left), f64::from(pixels.right));
        let (top, bottom) = (f64::from(pixels.top), f64::from(pixels.bottom));
        let range = |[a, b, c]: [f64; 3], origin: f32, length: f32, side: u32| {
            let scale = f64::from(side) / f64::from(length);
            let ends = [(left, top), (right, top), (left, bottom), (right, bottom)]
                .map(|(x, y)| ((x * a) + (y * b) + c - f64::from(origin)) * scale);
            let least = ends.into_iter().fold(f64::INFINITY, f64::min);
            let most = ends.into_iter().fold(f64::NEG_INFINITY, f64::max);
            // The shader computes with 24 bits of the largest term, and reads one texel beside each place.
            let terms = (left.abs().max(right.abs()) * a.abs())
                + (top.abs().max(bottom.abs()) * b.abs())
                + c.abs()
                + f64::from(origin).abs();
            let margin = 2.0 + (terms * scale.abs() / f64::from(1 << 20));
            let (first, last) = ((least - margin).floor(), (most + margin).ceil());
            // What is not finite is not less.
            if last - first < f64::from(side) {
                wrapped(first as i64, (last - first) as i64, side)
            } else {
                [[0, side], [0, 0]]
            }
        };
        Part {
            columns: range([m11, m21, dx], self.rect.x, self.rect.width, self.width),
            rows: range([m12, m22, dy], self.rect.y, self.rect.height, self.height),
        }
    }

    /// The transform from the space of the pattern to the surface. Its scale differs from that of the pattern by at most half
    /// a pixel per tile.
    #[must_use]
    pub fn transform(&self) -> Matrix {
        let axis = |origin: f32, length: f32, pixels: u32, flip: bool| {
            let pixels = f64::from(pixels);
            let scale = pixels / f64::from(length);
            let shift = f64::from(origin) * scale;
            if flip {
                ((-scale) as f32, (pixels + shift) as f32)
            } else {
                (scale as f32, (-shift) as f32)
            }
        };
        let (scale_x, dx) = axis(self.rect.x, self.rect.width, self.width, self.flip_x);
        let (scale_y, dy) = axis(self.rect.y, self.rect.height, self.height, self.flip_y);
        Matrix([scale_x, 0.0, 0.0, scale_y, dx, dy])
    }

    /// The pattern with the pixels of its tile, which have the size of this layout.
    #[must_use]
    pub fn shader<'a>(&self, tile: ImageRef<'a>) -> PatternShader<'a> {
        let scale = |pixels: u32, length: f32| (f64::from(pixels) / f64::from(length)) as f32;
        PatternShader {
            tile,
            phase: self.phase,
            space: self.space,
            origin: [self.rect.x, self.rect.y],
            scale: [
                scale(self.width, self.rect.width),
                scale(self.height, self.rect.height),
            ],
        }
    }
}

/// Draws a tile again and again.
#[derive(Debug, Clone, Copy)]
pub struct PatternShader<'a> {
    tile: ImageRef<'a>,
    phase: Option<[i32; 2]>,
    space: PaintSpace,
    origin: [f32; 2],
    scale: [f32; 2],
}

/// A coordinate reduced to 0 up to the size; 0 when it is not finite.
fn wrap(value: f32, size: f32) -> f32 {
    if !value.is_finite() {
        return 0.0;
    }
    let reduced = value - (size * (value / size).floor());
    if reduced >= size || reduced < 0.0 {
        0.0
    } else {
        reduced
    }
}

/// The two texels around a coordinate and the weight of the second in 1/256.
fn taps(coordinate: f32, size: u32) -> ([u32; 2], i32) {
    let coordinate = coordinate - 0.5;
    let floor = coordinate.floor();
    let weight = (((coordinate - floor) * 256.0) + 0.5).floor() as i32;
    // The first texel is -1 or a texel.
    let first = if floor < 0.0 {
        size.saturating_sub(1)
    } else {
        (floor as u32) % size.max(1)
    };
    let next = first + 1;
    ([first, if next == size { 0 } else { next }], weight)
}

fn texel(tile: &ImageRef<'_>, column: u32, row: u32) -> [u8; 4] {
    let (pixels, _) = tile.row(row).unwrap_or_default().as_chunks();
    let pixel = usize::try_from(column).ok();
    let pixel = pixel.and_then(|column| pixels.get(column));
    pixel.copied().unwrap_or_default()
}

impl Shader for PatternShader<'_> {
    fn shade(&self, _: &Kernels, x: i32, y: i32, pixels: &mut [[u8; 4]]) {
        let (width, height) = (self.tile.width(), self.tile.height());
        if let Some([phase_x, phase_y]) = self.phase {
            let position = |value: i32, phase: i32, period: u32| {
                (i64::from(value) - i64::from(phase)).rem_euclid(i64::from(period.max(1)))
            };
            let row = u32::try_from(position(y, phase_y, height)).ok();
            let row = row.and_then(|row| self.tile.row(row)).unwrap_or_default();
            let (row, _) = row.as_chunks::<4>();
            let column = usize::try_from(position(x, phase_x, width)).unwrap_or(0);
            let (end, start) = row.split_at_checked(column).unwrap_or_default();
            let (first, rest) = pixels.split_at_mut(start.len().min(pixels.len()));
            for (pixel, &color) in first.iter_mut().zip(start) {
                *pixel = color;
            }
            for (pixel, &color) in rest.iter_mut().zip(end.iter().chain(start).cycle()) {
                *pixel = color;
            }
            return;
        }
        let ([origin_x, origin_y], [scale_x, scale_y]) = (self.origin, self.scale);
        for (x, pixel) in (x..).zip(pixels) {
            let [paint_x, paint_y] = self.space.map(x, y);
            let u = wrap((paint_x - origin_x) * scale_x, width as f32);
            let v = wrap((paint_y - origin_y) * scale_y, height as f32);
            let (([left, right], weight_x), ([top, low], weight_y)) =
                (taps(u, width), taps(v, height));
            let corners = [(left, top), (right, top), (left, low), (right, low)]
                .map(|(column, row)| texel(&self.tile, column, row));
            *pixel = bilinear::mix(corners, weight_x, weight_y);
        }
    }
}

/// The place in an image for the center of a pixel of a tile that shows all of it: the two texels and the weight of the second.
fn image_taps(pixel: u32, pixels: u32, texels: u32) -> ([u32; 2], i32) {
    let place = ((f64::from(pixel) + 0.5) * f64::from(texels) / f64::from(pixels)) - 0.5;
    let floor = place.floor();
    let weight = (((place - floor) * 256.0) + 0.5).floor() as i32;
    let count = i64::from(texels.max(1));
    let texel = |index: i64| index.rem_euclid(count) as u32;
    (
        [texel(floor as i64), texel((floor as i64).saturating_add(1))],
        weight,
    )
}

/// Draws the pixels of a box of a tile that shows all of an image: those of the image when the size is the same, and else the four nearest
/// texels, wrapping at the ends, so that the tile repeats without a seam.
///
/// # Errors
///
/// [`Cancelled`]; the flag is polled every 64 rows.
pub fn draw_image(
    image: &ImageRef<'_>,
    layout: &Layout,
    part: &PixelBox,
    target: &mut SurfaceMut<'_>,
    cancel: Cancel<'_>,
) -> Result<(), Cancelled> {
    let (width, height) = (layout.width, layout.height);
    let is_copy = image.width() == width && image.height() == height;
    let place = |value: i32| u32::try_from(value).unwrap_or(0);
    let (left, right) = (place(part.left), place(part.right));
    for row in place(part.top)..place(part.bottom).min(height) {
        cancel.check_row(row)?;
        let Some(pixels) = target.row_mut(row) else {
            break;
        };
        let row = if layout.flip_y { height - 1 - row } else { row };
        let ([top, low], weight_y) = image_taps(row, height, image.height());
        let (pixels, _) = pixels.as_chunks_mut::<4>();
        let first = usize::try_from(left).unwrap_or(usize::MAX);
        let pixels = pixels.iter_mut().skip(first);
        for (column, pixel) in (left..right.min(width)).zip(pixels) {
            let column = if layout.flip_x {
                width - 1 - column
            } else {
                column
            };
            if is_copy {
                *pixel = texel(image, column, row);
                continue;
            }
            let ([left, right], weight_x) = image_taps(column, width, image.width());
            let corners = [(left, top), (right, top), (left, low), (right, low)]
                .map(|(column, row)| texel(image, column, row));
            *pixel = bilinear::mix(corners, weight_x, weight_y);
        }
    }
    Ok(())
}
