//! Every NEON kernel gives the bytes of the scalar one (T26.11.04, FR-NAT-151).
#![cfg(all(target_arch = "aarch64", target_endian = "little"))]
#![allow(
    clippy::unwrap_used,
    clippy::indexing_slicing,
    reason = "a helper of a test fails the test"
)]

mod support;

use ps_simd::{Level, detect};

fn on_neon(test: fn(Level)) {
    support::on(Level::Neon, detect::NEON, test);
}

#[test]
fn compositing() {
    on_neon(support::compositing);
}

#[test]
fn the_shortest_slice_ends_a_row() {
    on_neon(support::the_shortest_slice_ends_a_row);
}

#[test]
fn every_product_of_two_bytes() {
    on_neon(support::every_product_of_two_bytes);
}

#[test]
fn linear_gradients() {
    on_neon(support::linear_gradients);
}

#[test]
fn sampling() {
    on_neon(support::sampling);
}

#[test]
fn every_phase_at_the_extremes_of_the_texels() {
    on_neon(support::every_phase_at_the_extremes_of_the_texels);
}

#[test]
fn convolutions() {
    on_neon(support::convolutions);
}

#[test]
fn levels_of_a_blur() {
    on_neon(support::levels_of_a_blur);
}

#[test]
fn blending() {
    on_neon(support::blending);
}

#[test]
fn every_place_and_length() {
    on_neon(support::every_place_and_length);
}
