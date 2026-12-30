//! Runtime CPU feature detection and kernel dispatch (spec 26 section 3.1, S26.11).
//!
//! Bottom of the crate graph: depends on no other workspace crate.
//!
//! - [`detect`]: the instruction sets of the CPU, asked once per process.
//! - [`kernels`]: [`Kernels`], the functions that have a version for each instruction set.
//! - [`dispatch`]: [`Level`], and the kernels of a level or of the highest one that there is.
//! - [`scalar`]: the reference. Its functions for one pixel are what the other crates use where no kernel fits.
//! - `aarch64`: NEON, on little-endian `AArch64`.
//! - `x86`: SSE4.1, AVX2 and AVX-512, on x86-64. AVX-512 is only used when it is asked for ([`Level::is_automatic`]). 32-bit
//!   x86 and ARM have no kernels: they use the reference.
//! - `wasm`: `simd128`, in builds for WebAssembly that have the feature.
//!
//! Every version of a kernel gives the same bytes (FR-NAT-151). `cargo xtask test` refuses sources of this crate that use fused
//! multiply-add, approximate reciprocals or approximate reciprocal square roots.

#[cfg(all(target_arch = "aarch64", target_endian = "little"))]
mod aarch64;
pub mod detect;
pub mod dispatch;
pub mod kernels;
pub mod scalar;
#[cfg(all(target_arch = "wasm32", target_feature = "simd128"))]
mod wasm;
#[cfg(target_arch = "x86_64")]
mod x86;

pub use dispatch::Level;
pub use kernels::Kernels;

use kernels::Pixel;

/// Blends a premultiplied source with a pixel by a function of the straight colors of the backdrop and the source, for blend
/// modes without a kernel. `backdrop_alpha` is the alpha of everything under the source.
pub fn blend_pixel(
    evaluate: impl Fn([f32; 3], [f32; 3]) -> [f32; 3],
    pixel: &mut Pixel,
    backdrop_alpha: u8,
    source: Pixel,
) {
    scalar::blend::blend_pixel(evaluate, pixel, backdrop_alpha, source);
}
