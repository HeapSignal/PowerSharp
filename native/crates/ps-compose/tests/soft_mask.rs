//! Soft masks (T26.09.03, FR-NAT-069): the pages of `softmask.txt`, with alpha and luminosity masks, with and without a backdrop
//! color and a transfer table, have the pixels of the managed rasterizer.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

#[path = "page/fixture.rs"]
mod fixture;
#[path = "../../ps-geom/tests/support/mod.rs"]
mod kernels;
mod page;

use fixture::check;

#[test]
fn masks_have_the_managed_pixels() {
    // The first eight have each kind of mask with and without what is optional, with and without bounds, and one has an effect.
    assert_eq!(check("softmask.txt", "mask.", 8), 24);
}
