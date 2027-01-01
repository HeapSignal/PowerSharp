//! Cancellation of a render call through the ABI (T26.03.04, FR-NAT-030).
#![allow(
    clippy::disallowed_methods,
    clippy::expect_used,
    clippy::indexing_slicing,
    clippy::unwrap_used,
    reason = "a helper of a test fails the test, and the test measures time"
)]

mod calls;
mod scene;
#[path = "../../ps-dl/tests/support/mod.rs"]
mod support;

use core::ffi::c_void;
use core::ptr;
use core::sync::atomic::{AtomicI32, AtomicU32, Ordering};
use std::time::{Duration, Instant};

use powersharp_render::abi_types::{
    PS_ERR_CANCELLED, PS_FORMAT_RGBA8_PREMUL, PS_OK, PsCallbacks, PsImageDesc, PsStatus,
};
use scene::Scene;
use support::*;

static PIXEL: [u8; 4] = [0; 4];

#[derive(Default)]
struct Host {
    flag: AtomicI32,
    got: AtomicU32,
    released: AtomicU32,
}

impl Host {
    fn callbacks(&self) -> PsCallbacks {
        PsCallbacks {
            user: ptr::from_ref(self).cast_mut().cast(),
            get_image: Some(get_image),
            release_image: Some(release_image),
            cancel_flag: self.flag.as_ptr(),
            ..calls::callbacks()
        }
    }
}

/// Delivers one pixel after a millisecond of work.
unsafe extern "C" fn get_image(
    user: *mut c_void,
    _image: u32,
    _width: u32,
    _height: u32,
    out: *mut PsImageDesc,
) -> PsStatus {
    // SAFETY: `user` is the `Host` of the test.
    let host = unsafe { &*user.cast::<Host>() };
    host.got.fetch_add(1, Ordering::Relaxed);
    let start = Instant::now();
    while start.elapsed() < Duration::from_millis(1) {
        core::hint::spin_loop();
    }
    // SAFETY: `out` is a valid out pointer (the ABI contract).
    unsafe {
        out.write(PsImageDesc {
            pixels: PIXEL.as_ptr(),
            width: 1,
            height: 1,
            stride: 4,
            format: PS_FORMAT_RGBA8_PREMUL,
        });
    }
    PS_OK
}

unsafe extern "C" fn release_image(user: *mut c_void, _image: u32, _desc: *const PsImageDesc) {
    // SAFETY: as for `get_image`.
    let host = unsafe { &*user.cast::<Host>() };
    host.released.fetch_add(1, Ordering::Relaxed);
}

/// A page that draws `count` images.
fn many_images(count: u32) -> Scene {
    let mut file = File::minimal();
    let records = (0..count).flat_map(|handle| raster_image(handle).0);
    file.put(IMAGES, 128, Bytes(records.collect()));
    let page: Vec<Bytes> = (0..count).map(draw_image).collect();
    file.streams(&page, &[]);
    Scene::new(&file)
}

#[test]
fn a_flag_set_before_the_call_ends_it_without_a_callback() {
    let scene = many_images(3);
    let host = Host::default();
    host.flag.store(1, Ordering::Relaxed);

    let status = scene.page(&calls::PAGE_PARAMS, &host.callbacks());

    assert_eq!(status, PS_ERR_CANCELLED);
    assert_eq!(scene.last_error(), "the cancel flag was set");
    assert_eq!(host.got.load(Ordering::Relaxed), 0);
}

/// An image and then one wide stroke with thousands of round joins.
fn a_long_stroke() -> Scene {
    let corners = 8_000;
    let mut file = File::minimal();
    file.put(IMAGES, 128, raster_image(0));
    let points = (0..corners).flat_map(|index| [(index % 2) as f32 * 50.0, (index % 3) as f32]);
    let mut verbs = vec![1; corners];
    verbs[0] = 0;
    file.put(
        PATHS,
        16,
        Bytes::new()
            .u32(0)
            .u32(corners as u32)
            .u32(0)
            .u32(corners as u32),
    );
    file.put(PATH_VERBS, 1, Bytes(verbs));
    file.put(
        PATH_POINTS,
        8,
        Bytes::new().f32(&points.collect::<Vec<f32>>()),
    );
    let stroke = Bytes::new()
        .f32(&[4_000.0, 10.0, 0.0])
        .zeros(8)
        .zeros(1)
        .u8(1)
        .zeros(2);
    file.put(STROKES, 24, stroke);
    file.put(PAINTS, 80, solid([1.0, 0.0, 0.0, 1.0]));
    file.streams(&[draw_image(0), op(9).u32(0).u32(0).u32(0)], &[]);
    Scene::new(&file)
}

/// Draws the page and sets the flag a time after its image was asked for: how long the call went on then, or `None` when it was done
/// before.
fn stop_after(scene: &Scene, delay: Duration) -> Option<Duration> {
    let host = Host::default();
    let (status, stored, returned) = std::thread::scope(|scope| {
        let setter = scope.spawn(|| {
            while host.got.load(Ordering::Relaxed) == 0 {
                std::thread::yield_now();
            }
            let start = Instant::now();
            while start.elapsed() < delay {
                std::thread::yield_now();
            }
            let now = Instant::now();
            host.flag.store(1, Ordering::Relaxed);
            now
        });
        let status = scene.page(&calls::PAGE_PARAMS, &host.callbacks());
        let returned = Instant::now();
        (status, setter.join().unwrap(), returned)
    });
    (status == PS_ERR_CANCELLED).then(|| returned.saturating_duration_since(stored))
}

/// The steps of a stroke follow each other: its corners, its outline, the edges of that and their cells. The flag is set at moments
/// all over them, because each step has to look at it.
#[test]
#[cfg_attr(miri, ignore = "the test measures time")]
fn a_flag_set_during_one_stroke_ends_it_within_10_ms() {
    const MOMENTS: u32 = 16;
    let scene = a_long_stroke();
    let start = Instant::now();
    let status = scene.page(&calls::PAGE_PARAMS, &Host::default().callbacks());
    let whole = start.elapsed();
    assert_eq!(status, PS_OK, "{}", scene.last_error());

    for moment in 0..MOMENTS {
        let delay = whole * moment / MOMENTS;
        // The time includes whatever else the machine does, so the best of a few calls counts.
        let mut best = None;
        for _ in 0..10 {
            best = best.into_iter().chain(stop_after(&scene, delay)).min();
            if best.is_some_and(|best| best < Duration::from_millis(10)) {
                break;
            }
        }
        // A call that is always done before its flag is set was not slow.
        assert!(
            best.is_none_or(|best| best < Duration::from_millis(10)),
            "{best:?} after {delay:?} of {whole:?}"
        );
    }
}

#[test]
fn a_flag_set_by_another_thread_ends_the_call_within_10_ms() {
    // Miri takes a thousand times as long, and its time says nothing: there the call has to end before it asks for all images, with the
    // race between the two threads that the other runs have.
    let (images, calls) = if cfg!(miri) { (100, 2) } else { (10_000, 10) };
    let scene = many_images(images);
    // The time includes whatever else the machine does, so the best of a few calls counts.
    let best = (0..calls)
        .map(|_| {
            let host = Host::default();
            let (status, stored, returned) = std::thread::scope(|scope| {
                let setter = scope.spawn(|| {
                    while host.got.load(Ordering::Relaxed) < 5 {
                        std::thread::yield_now();
                    }
                    let now = Instant::now();
                    host.flag.store(1, Ordering::Relaxed);
                    now
                });
                let status = scene.page(&calls::PAGE_PARAMS, &host.callbacks());
                let returned = Instant::now();
                (status, setter.join().unwrap(), returned)
            });
            assert_eq!(status, PS_ERR_CANCELLED);
            let got = host.got.load(Ordering::Relaxed);
            assert!((5..images).contains(&got), "{got}");
            assert_eq!(host.released.load(Ordering::Relaxed), got);
            returned.duration_since(stored)
        })
        .min()
        .unwrap();

    assert!(cfg!(miri) || best < Duration::from_millis(10), "{best:?}");
}
