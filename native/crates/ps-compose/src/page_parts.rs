//! A page that the threads draw in parts (spec 26 section 6.3, NFR-NAT-002, D-202).
//!
//! The steps of a page are mostly too small to be shared one by one. So the page is cut into parts of whole rows, and each thread
//! draws all commands for its part: a command that does not reach into the rows of the part costs its bounds only. The edges of a
//! shape are cut and rounded for the whole page, and only their cells are left out above and below ([`PathCoverage::limit`]), so each
//! pixel gets what it gets when one thread draws the page.
//!
//! Layers, pattern tiles and the maps of shape gradients are surfaces of their own, which each thread would have to draw as a whole.
//! A page with one of them is drawn command by command, and the steps with many pixels are shared as before.
//!
//! What a call answers must not depend on the threads, but a part needs less memory than the page and several parts may need more. So each
//! thread has a small account of its own ([`allowance`]): when all parts stay within theirs, one thread would have had enough for the page.
//! A part that fails, other than by the cancel flag, takes nothing with it: the page was one colour before (the binding fills it), it gets
//! this colour again, and one command after the other is drawn. A page that was not one colour is never drawn in parts.
//!
//! [`PathCoverage::limit`]: ps_raster::PathCoverage::limit

use core::sync::atomic::{AtomicU64, Ordering};
use std::sync::{Mutex, PoisonError};

use ps_dl::{Opcode, PaintKind};
use ps_geom::matrix::Matrix;
use ps_raster::bands::{Lane, share};
use ps_raster::{BYTES_PER_PIXEL, Budget, Charge, RasterError, SurfaceMut};

use crate::caches::Caches;
use crate::executor::{ExecuteError, Execution, draw_rows};
use crate::state::Scratch;

/// The least pixels of a page for each thread.
const LEAST_PIXELS: usize = 1 << 18;

/// The parts for each thread, so that one with an easy part takes another.
const PARTS: usize = 3;

/// The most parts, one for each bit of [`Filled::begun`].
const MOST_PARTS: usize = 64;

/// The bytes of commands above which each thread has one part: each part walks through all commands.
const MANY_COMMANDS: usize = 1 << 16;

/// The most commands that a part executes, those of repeated sub-lists counted each time.
const MOST_COMMANDS: u64 = 1 << 16;

/// What the page needs at most for tables that its parts do without, and so has to be left besides the allowances.
const TABLES: u64 = 16 << 20;

/// How much more the buffers for a whole page have than those for its parts together: twice for lists in the place of sums
/// ([`ps_raster::PathCoverage`]), twice for room to grow, and the old buffer while the new one is filled.
const SLACK: u64 = 8;

/// The bytes that each thread may use, so that one thread would have enough for the page if all parts do; `None` when that is nothing.
fn allowance(budget: &Budget, parts: u32) -> Option<u64> {
    let free = budget
        .limit()
        .saturating_sub(budget.used())
        .checked_sub(TABLES)?;
    free.checked_div(u64::from(parts).saturating_mul(SLACK))
        .filter(|&bytes| bytes > 0)
}

/// What a thread draws its parts with.
struct Tools<'a> {
    scratch: Scratch,
    caches: Caches<'a>,
    /// The account of the thread.
    own: &'a Budget,
    /// For the glyphs that the scratch keeps.
    kept: Option<Charge<'a>>,
}

/// Gives each thread its tools. The glyphs that a thread has drawn stay for its next page, the other buffers do not.
struct Helpers<'a> {
    idle: Mutex<Vec<Scratch>>,
    /// The accounts that no thread has yet.
    accounts: Mutex<core::slice::Iter<'a, Budget>>,
    budget: &'a Budget,
    outlines: usize,
}

impl<'a> Helpers<'a> {
    fn tools(&self, mut scratch: Scratch) -> Option<Tools<'a>> {
        let own = self
            .accounts
            .lock()
            .unwrap_or_else(PoisonError::into_inner)
            .next()?;
        scratch.release_buffers(self.budget);
        let kept = scratch.glyphs.begin(self.outlines, self.budget);
        Some(Tools {
            kept,
            caches: Caches::new(own, MOST_COMMANDS),
            own,
            scratch,
        })
    }

    /// Gives back what the thread has paid; what stays in the scratch is paid from no account of the page.
    fn finish(&self, tools: Tools<'a>) -> Scratch {
        let Tools {
            mut scratch,
            own,
            kept,
            ..
        } = tools;
        scratch.release_buffers(own);
        if kept.is_none() {
            scratch.glyphs.release(own);
        }
        scratch
    }
}

impl<'a> Lane for Helpers<'a> {
    type Scratch = Tools<'a>;

    fn open(&self) -> Option<Tools<'a>> {
        let mut idle = self.idle.lock().unwrap_or_else(PoisonError::into_inner);
        let scratch = idle.pop().unwrap_or_default();
        drop(idle);
        self.tools(scratch)
    }

    fn close(&self, tools: Tools<'a>) {
        let mut scratch = self.finish(tools);
        let mut idle = self.idle.lock().unwrap_or_else(PoisonError::into_inner);
        if idle.try_reserve(1).is_ok() {
            idle.push(scratch);
        } else {
            scratch.glyphs.release(self.budget);
        }
    }
}

/// Why the parts were not finished.
enum Stop {
    Cancelled(ExecuteError),
    /// One thread has to draw the page.
    Again,
}

/// The colour that the whole page has before it is drawn, and the parts that have been drawn on.
struct Filled {
    color: u32,
    begun: AtomicU64,
}

impl Filled {
    /// Notes that a part is drawn on; `false` when it has other pixels.
    fn begin(&self, index: u32, part: &mut SurfaceMut<'_>) -> bool {
        let is_filled = part.rows_mut().all(|row| {
            let (pixels, _) = row.as_chunks::<BYTES_PER_PIXEL>();
            let differs =
                |differs, pixel: &[u8; 4]| differs | (u32::from_ne_bytes(*pixel) ^ self.color);
            pixels.iter().fold(0, differs) == 0
        });
        if is_filled {
            let bit = 1_u64.checked_shl(index).unwrap_or(0);
            self.begun.fetch_or(bit, Ordering::Relaxed);
        }
        is_filled
    }

    /// Undoes what was drawn.
    fn restore(&self, index: u32, part: &mut SurfaceMut<'_>) {
        if self.begun.load(Ordering::Relaxed) & 1_u64.checked_shl(index).unwrap_or(0) != 0 {
            for row in part.rows_mut() {
                row.as_chunks_mut::<BYTES_PER_PIXEL>()
                    .0
                    .fill(self.color.to_ne_bytes());
            }
        }
    }
}

/// Whether nothing on the page has a surface of its own.
fn is_plain(execution: &Execution<'_>) -> bool {
    let features = &execution.list.features;
    execution.island.is_none()
        && !features.has_opcode(Opcode::PushLayer)
        && !features.has_paint(PaintKind::Pattern)
        && !features.has_paint(PaintKind::ShapeGradient)
        && execution
            .list
            .images
            .iter()
            .all(|image| image.vector.is_none())
}

/// Draws the page in parts; `false` when it was not and the target is as before.
///
/// # Errors
///
/// The cancellation of the call.
pub(crate) fn draw(
    execution: &Execution<'_>,
    scratch: &mut Scratch,
    target: &mut SurfaceMut<'_>,
) -> Result<bool, ExecuteError> {
    let pixels = usize::try_from(target.geometry().pixel_count()).unwrap_or(usize::MAX);
    let lanes = execution.crew.lanes(pixels, LEAST_PIXELS);
    if lanes < 2 || !is_plain(execution) {
        return Ok(false);
    }
    let first = target
        .row(0)
        .and_then(|row| row.first_chunk::<BYTES_PER_PIXEL>());
    let Some(&color) = first else {
        return Ok(false);
    };
    let filled = Filled {
        color: u32::from_ne_bytes(color),
        begun: AtomicU64::new(0),
    };
    let each = if execution.list.commands.len() > MANY_COMMANDS {
        1
    } else {
        PARTS
    };
    let parts = u32::try_from(lanes.saturating_mul(each).min(MOST_PARTS)).unwrap_or(1);
    let height = target.height().div_ceil(parts).max(1);

    let (page, alone) = (*execution, execution.crew.alone());
    let lanes = lanes.min(MOST_PARTS);
    let Some(bytes) = allowance(execution.budget, parts) else {
        return Ok(false);
    };
    // Less than an eighth of what is free, as there are at least as many parts as threads.
    let all = usize::try_from(bytes).unwrap_or(usize::MAX);
    let Ok(_paid) = execution.budget.charge(all.saturating_mul(lanes)) else {
        return Ok(false);
    };
    let accounts: [Budget; MOST_PARTS] = core::array::from_fn(|_| Budget::new(bytes));
    let helpers = Helpers {
        idle: Mutex::new(core::mem::take(&mut scratch.helpers)),
        accounts: Mutex::new(accounts.iter()),
        budget: execution.budget,
        outlines: execution.list.outlines.len(),
    };
    let Some(mut own) = helpers.tools(core::mem::take(scratch)) else {
        return Ok(false);
    };
    // Other functions, because the accounts do not live as long as what the page borrows.
    let (outlines, images) = (page.outlines, page.images);
    let outlines = |outline| outlines(outline);
    let images = |image| images(image);
    let drawn = share(
        (execution.crew, lanes),
        (&helpers, &mut own),
        (0..).zip(target.reborrow().parts_mut(height)),
        |tools, (index, mut part): (u32, SurfaceMut<'_>)| {
            if !filled.begin(index, &mut part) {
                return Err(Stop::Again);
            }
            // The crew of the call belongs to its thread, so only the other fields are taken.
            let execution = Execution {
                list: page.list,
                outlines: &outlines,
                images: &images,
                interpolation: page.interpolation,
                transform: Matrix(page.transform.0),
                grid: page.grid,
                antialias: page.antialias,
                skip_background: page.skip_background,
                island: None,
                max_depth: page.max_depth,
                max_commands: page.max_commands.min(MOST_COMMANDS),
                max_pixels: page.max_pixels,
                max_layer_pixels: page.max_layer_pixels,
                max_effect_radius: page.max_effect_radius,
                crew: alone,
                budget: tools.own,
                cancel: page.cancel,
            };
            tools.caches.commands_left = execution.max_commands;
            draw_rows(&execution, &mut tools.scratch, &mut tools.caches, &mut part).map_err(
                |error| match error {
                    ExecuteError::Raster(RasterError::Cancelled) => Stop::Cancelled(error),
                    _ => Stop::Again,
                },
            )
        },
    );
    *scratch = helpers.finish(own);
    scratch.helpers = helpers
        .idle
        .into_inner()
        .unwrap_or_else(PoisonError::into_inner);
    match drawn {
        Ok(()) => Ok(true),
        Err(Stop::Cancelled(error)) => Err(error),
        Err(Stop::Again) => {
            scratch.release_helpers(execution.budget);
            for (index, mut part) in (0..).zip(target.reborrow().parts_mut(height)) {
                filled.restore(index, &mut part);
            }
            Ok(false)
        }
    }
}
