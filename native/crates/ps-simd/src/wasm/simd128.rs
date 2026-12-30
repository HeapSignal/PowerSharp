//! The `simd128` kernels for compositing and linear gradients (T26.11.07, FR-NAT-153). WebAssembly cannot ask for a feature at run time: this
//! module is there exactly when the library is built with `-C target-feature=+simd128`. The other kernels are the scalar ones, for which the
//! compiler uses the same instructions where it can.
//!
//! Registers are made from items and taken apart into items, which the compiler turns into loads and stores, so nothing here needs `unsafe`.
//! The pixels that fill no register go to the scalar kernel.

use core::arch::wasm32::*;

use crate::Level;
use crate::kernels::{Extend, Kernels, LinearRow, Pixel};
use crate::scalar;

pub(crate) static KERNELS: Kernels = Kernels {
    level: Level::Simd128,
    color_over,
    colors_over,
    layer_over,
    mask,
    linear,
    ..scalar::KERNELS
};

/// Four pixels as bytes.
#[inline]
fn load_pixels(pixels: &[Pixel; 4]) -> v128 {
    let [a, b, c, d] = pixels.map(u32::from_le_bytes);
    u32x4(a, b, c, d)
}

#[inline]
fn items(register: v128) -> [u32; 4] {
    [
        u32x4_extract_lane::<0>(register),
        u32x4_extract_lane::<1>(register),
        u32x4_extract_lane::<2>(register),
        u32x4_extract_lane::<3>(register),
    ]
}

#[inline]
fn store_pixels(pixels: &mut [Pixel; 4], register: v128) {
    *pixels = items(register).map(u32::to_le_bytes);
}

/// The products of bytes / 255, rounded to the nearest: with x the product, (x + 128 + ((x + 128) >> 8)) >> 8, whose sum stays
/// below 2^16.
#[inline]
fn multiply(a: v128, b: v128) -> v128 {
    let half = u16x8_splat(128);
    let divide = |x: v128| {
        let y = u16x8_add(x, half);
        u16x8_shr(u16x8_add(y, u16x8_shr(y, 8)), 8)
    };
    u8x16_narrow_i16x8(
        divide(u16x8_extmul_low_u8x16(a, b)),
        divide(u16x8_extmul_high_u8x16(a, b)),
    )
}

/// 255 less the alpha of each pixel, for each of its channels.
#[inline]
fn rest_of(colors: v128) -> v128 {
    v128_not(i8x16_shuffle::<
        3,
        3,
        3,
        3,
        7,
        7,
        7,
        7,
        11,
        11,
        11,
        11,
        15,
        15,
        15,
        15,
    >(colors, colors))
}

fn color_over(pixels: &mut [Pixel], color: Pixel) {
    let source = u32x4_splat(u32::from_le_bytes(color));
    let rest = rest_of(source);
    let (chunks, tail) = pixels.as_chunks_mut::<4>();
    for chunk in chunks {
        let under = multiply(load_pixels(chunk), rest);
        store_pixels(chunk, u8x16_add_sat(source, under));
    }
    (scalar::KERNELS.color_over)(tail, color);
}

fn colors_over(pixels: &mut [Pixel], colors: &[Pixel], coverage: u8) {
    let factor = u8x16_splat(coverage);
    let length = pixels.len().min(colors.len());
    let (pixels, _) = pixels.split_at_mut(length);
    let (colors, _) = colors.split_at(length);
    let ((chunks, tail), (color_chunks, color_tail)) =
        (pixels.as_chunks_mut::<4>(), colors.as_chunks::<4>());
    for (chunk, colors) in chunks.iter_mut().zip(color_chunks) {
        let mut source = load_pixels(colors);
        if coverage != u8::MAX {
            source = multiply(source, factor);
        }
        let under = multiply(load_pixels(chunk), rest_of(source));
        store_pixels(chunk, u8x16_add_sat(source, under));
    }
    (scalar::KERNELS.colors_over)(tail, color_tail, coverage);
}

fn layer_over(pixels: &mut [Pixel], layer: &[Pixel], opacity: u8, coverage: Option<&[u8]>) {
    let factor = u8x16_splat(opacity);
    let length = pixels.len().min(layer.len());
    let length = coverage.map_or(length, |coverage| length.min(coverage.len()));
    let (pixels, _) = pixels.split_at_mut(length);
    let (layer, _) = layer.split_at(length);
    let coverage = coverage.map(|coverage| coverage.split_at(length).0.as_chunks::<4>());
    let ((chunks, tail), (layer_chunks, layer_tail)) =
        (pixels.as_chunks_mut::<4>(), layer.as_chunks::<4>());
    let mut covered = coverage.map(|(chunks, _)| chunks.iter());
    for (chunk, layer) in chunks.iter_mut().zip(layer_chunks) {
        let mut source = load_pixels(layer);
        if opacity != u8::MAX {
            source = multiply(source, factor);
        }
        if let Some(&coverage) = covered.as_mut().and_then(Iterator::next) {
            // One coverage for the four channels of a pixel.
            let coverage = u32x4_splat(u32::from_le_bytes(coverage));
            let spread =
                i8x16_shuffle::<0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3>(coverage, coverage);
            source = multiply(source, spread);
        }
        let under = multiply(load_pixels(chunk), rest_of(source));
        store_pixels(chunk, u8x16_add(source, under));
    }
    let coverage = coverage.map(|(_, tail)| tail);
    (scalar::KERNELS.layer_over)(tail, layer_tail, opacity, coverage);
}

fn mask(target: &mut [u8], outer: &[u8], coverage: u8) {
    let factor = u8x16_splat(coverage);
    let length = target.len().min(outer.len());
    let (target, _) = target.split_at_mut(length);
    let (outer, _) = outer.split_at(length);
    // Sixteen bytes are as long as four pixels.
    let ((chunks, tail), (outer_chunks, outer_tail)) =
        (target.as_chunks_mut::<4>(), outer.as_chunks::<4>());
    let ((chunks, chunk_tail), (outer_chunks, outer_chunk_tail)) =
        (chunks.as_chunks_mut::<4>(), outer_chunks.as_chunks::<4>());
    for (chunk, outer) in chunks.iter_mut().zip(outer_chunks) {
        store_pixels(chunk, multiply(load_pixels(outer), factor));
    }
    let scalar = scalar::KERNELS.mask;
    scalar(
        chunk_tail.as_flattened_mut(),
        outer_chunk_tail.as_flattened(),
        coverage,
    );
    scalar(tail, outer_tail, coverage);
}

/// The place among the stops, 0 to 1.
#[inline]
fn extend(mode: Extend, t: v128) -> v128 {
    let (zero, one) = (f32x4_splat(0.0), f32x4_splat(1.0));
    let is_inside = v128_and(f32x4_ge(t, zero), f32x4_le(t, one));
    // The end that is nearer; 0 for NaN.
    let end = v128_bitselect(one, zero, f32x4_gt(t, zero));
    let folded = match mode {
        Extend::Pad => return v128_bitselect(t, end, is_inside),
        Extend::Repeat => f32x4_sub(t, f32x4_floor(t)),
        Extend::Reflect => {
            let two = f32x4_splat(2.0);
            let periods = f32x4_floor(f32x4_mul(t, f32x4_splat(0.5)));
            let folded = f32x4_sub(t, f32x4_mul(two, periods));
            v128_bitselect(folded, f32x4_sub(two, folded), f32x4_le(folded, one))
        }
    };
    let is_finite = f32x4_lt(f32x4_abs(t), f32x4_splat(f32::INFINITY));
    v128_bitselect(t, v128_bitselect(folded, end, is_finite), is_inside)
}

/// Four parameters at a time, with the operations of the scalar kernel in its order.
fn linear(row: &LinearRow<'_>, pixels: &mut [Pixel]) {
    let half = f32x4_splat(0.5);
    let [m11, m12, _, _, dx, dy] = row.from_device.map(|v| f32x4_splat(v));
    let [_, _, m21, m22, _, _] = row.from_device;
    let y = row.y as f32 + 0.5;
    let (y_m21, y_m22) = (f32x4_splat(y * m21), f32x4_splat(y * m22));
    let ([start_x, start_y], [axis_x, axis_y]) = (
        row.start.map(|v| f32x4_splat(v)),
        row.axis.map(|v| f32x4_splat(v)),
    );
    let length = f32x4_splat(row.length_squared);
    let last = f32x4_splat(1023.0);
    let steps = i32x4(0, 1, 2, 3);
    let (chunks, tail) = pixels.as_chunks_mut::<4>();
    let mut first = row.x;
    for chunk in chunks {
        let x = f32x4_add(
            f32x4_convert_i32x4(i32x4_add(i32x4_splat(first), steps)),
            half,
        );
        let point_x = f32x4_add(f32x4_add(dx, f32x4_mul(x, m11)), y_m21);
        let point_y = f32x4_add(f32x4_add(dy, f32x4_mul(x, m12)), y_m22);
        let along = f32x4_add(
            f32x4_mul(f32x4_sub(point_x, start_x), axis_x),
            f32x4_mul(f32x4_sub(point_y, start_y), axis_y),
        );
        let t = extend(row.extend, f32x4_div(along, length));
        let indices = u32x4_trunc_sat_f32x4(f32x4_add(f32x4_mul(t, last), half));
        for (pixel, index) in chunk.iter_mut().zip(items(indices)) {
            // The parameter is at most 1, so the index is in the table.
            *pixel = row.table.get(index as usize).copied().unwrap_or_default();
        }
        first = first.wrapping_add(4);
    }
    (scalar::KERNELS.linear)(&LinearRow { x: first, ..*row }, tail);
}
