//! Blur, soft edge and glow (T26.09.04, FR-NAT-070) at radii from 0.5 to 50 pixels: the `blur` pages of `effects.txt` have the
//! pixels of the managed rasterizer.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

#[path = "page/fixture.rs"]
mod fixture;
#[path = "../../ps-geom/tests/support/mod.rs"]
mod kernels;
mod page;

use fixture::check;

#[test]
fn blurs_have_the_managed_pixels() {
    assert_eq!(check("effects.txt", "blur.grow", usize::MAX), 7);
    assert_eq!(check("effects.txt", "blur.keep", usize::MAX), 7);
}

#[test]
fn soft_edges_have_the_managed_pixels() {
    assert_eq!(check("effects.txt", "blur.edge", usize::MAX), 7);
}

#[test]
fn glows_have_the_managed_pixels() {
    assert_eq!(check("effects.txt", "blur.glow", usize::MAX), 7);
}
