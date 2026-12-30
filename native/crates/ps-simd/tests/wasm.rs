//! Every `simd128` kernel gives the bytes of the scalar one, and a build has them exactly when it is compiled with the feature (T26.11.07,
//! FR-NAT-151, FR-NAT-153). The weekly run of the `native` workflow starts this under Node.js, with the feature and without it.
#![cfg(target_arch = "wasm32")]
#![allow(
    clippy::unwrap_used,
    clippy::indexing_slicing,
    reason = "a helper of a test fails the test"
)]

#[cfg(target_feature = "simd128")]
mod support;

use ps_simd::{Kernels, Level, detect};

#[test]
fn the_build_decides() {
    let is_built = cfg!(target_feature = "simd128");
    assert_eq!(
        detect::features(),
        if is_built { detect::SIMD128 } else { 0 }
    );
    assert_eq!(Kernels::of(Level::Simd128).is_some(), is_built);
    let best = if is_built {
        Level::Simd128
    } else {
        Level::Scalar
    };
    assert_eq!(Kernels::best().level, best);
}

#[test]
#[cfg(target_feature = "simd128")]
fn compositing() {
    support::compositing(Level::Simd128);
}

#[test]
#[cfg(target_feature = "simd128")]
fn the_shortest_slice_ends_a_row() {
    support::the_shortest_slice_ends_a_row(Level::Simd128);
}

#[test]
#[cfg(target_feature = "simd128")]
fn every_product_of_two_bytes() {
    support::every_product_of_two_bytes(Level::Simd128);
}

#[test]
#[cfg(target_feature = "simd128")]
fn linear_gradients() {
    support::linear_gradients(Level::Simd128);
}

#[test]
#[cfg(target_feature = "simd128")]
fn sampling() {
    support::sampling(Level::Simd128);
}

#[test]
#[cfg(target_feature = "simd128")]
fn every_phase_at_the_extremes_of_the_texels() {
    support::every_phase_at_the_extremes_of_the_texels(Level::Simd128);
}

#[test]
#[cfg(target_feature = "simd128")]
fn convolutions() {
    support::convolutions(Level::Simd128);
}

#[test]
#[cfg(target_feature = "simd128")]
fn levels_of_a_blur() {
    support::levels_of_a_blur(Level::Simd128);
}

#[test]
#[cfg(target_feature = "simd128")]
fn blending() {
    support::blending(Level::Simd128);
}

#[test]
#[cfg(target_feature = "simd128")]
fn every_place_and_length() {
    support::every_place_and_length(Level::Simd128);
}
