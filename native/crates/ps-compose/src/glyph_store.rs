//! The coverage of glyphs that a context keeps from page to page.
//!
//! An outline is an index of one display list, and every page is a list of its own. So the store gives each outline that it has seen a
//! name and keeps a copy of its geometry: an outline of the next page that is equal to it, bit by bit, has the same name and finds the
//! masks of it. The pages of a deck share fonts and sizes, so most glyphs are rasterized once for all of them.
//!
//! What the store keeps shows in the time of a page and nowhere else. Its memory has an account of its own of [`KEPT_BYTES`], and
//! each call charges all of it to the budget of the context, whatever the store holds. So a page that the budget refuses is refused
//! after other pages as well as alone. A budget that is small, or full, gets the masks of one page only.

use ps_dl::{Point, Segments, Verb};
use ps_raster::glyph_mask_cache::{GlyphKey, GlyphMask, GlyphMaskCache};
use ps_raster::hash_index::{HashIndex, mix};
use ps_raster::{Budget, Buffer, Charge, PixelBox};

/// The account of the store: the masks and as much for the outlines.
const KEPT_BYTES: usize = 8 << 20;

/// The least budget of a context whose store keeps something from page to page.
const LEAST_BUDGET: u64 = 64 << 20;

/// The most outlines and points that are kept for the next page.
const MOST_OUTLINES: usize = 4096;
const MOST_POINTS: usize = 1 << 18;

/// An outline of the page that has no name yet.
const UNSEEN: u32 = u32::MAX;

/// An outline that was seen: where its verbs and points begin; they end where those of the next one begin.
#[derive(Debug, Clone, Copy)]
struct Known {
    verbs: usize,
    points: usize,
}

/// The masks of glyphs and the names of their outlines.
#[derive(Debug)]
pub(crate) struct GlyphStore {
    pub(crate) masks: GlyphMaskCache,
    /// What the masks and names are paid from while the store keeps them.
    account: Budget,
    keeps: bool,
    /// The name of each outline of the page.
    page: Buffer<u32>,
    known: Buffer<Known>,
    index: HashIndex,
    verbs: Buffer<Verb>,
    points: Buffer<Point>,
}

impl Default for GlyphStore {
    fn default() -> Self {
        Self::new(GlyphMaskCache::default())
    }
}

fn is_same_point(a: &Point, b: &Point) -> bool {
    a.map(f32::to_bits) == b.map(f32::to_bits)
}

impl GlyphStore {
    pub(crate) const fn new(masks: GlyphMaskCache) -> Self {
        Self {
            masks,
            account: Budget::new(KEPT_BYTES as u64),
            keeps: false,
            page: Buffer::new(),
            known: Buffer::new(),
            index: HashIndex::new(),
            verbs: Buffer::new(),
            points: Buffer::new(),
        }
    }

    /// Starts a page with so many outlines. The charge is for as long as it is drawn.
    pub(crate) fn begin<'a>(&mut self, outlines: usize, budget: &'a Budget) -> Option<Charge<'a>> {
        let charge = if budget.limit() >= LEAST_BUDGET {
            budget.charge(KEPT_BYTES).ok()
        } else {
            None
        };
        let is_full = self.known.len() > MOST_OUTLINES || self.points.len() > MOST_POINTS;
        if !self.keeps || charge.is_none() || is_full {
            self.release(budget);
        }
        self.keeps = charge.is_some();
        if self.keeps && self.page.fill(&self.account, outlines, UNSEEN).is_err() {
            // Without its table the page draws without names, and so without masks.
            self.page.clear();
        }
        charge
    }

    /// The account of the masks.
    pub(crate) const fn budget<'b>(&'b self, budget: &'b Budget) -> &'b Budget {
        if self.keeps { &self.account } else { budget }
    }

    /// Whether a mask over a box would be kept.
    pub(crate) fn accepts(&self, pixels: &PixelBox, budget: &Budget) -> bool {
        self.masks.accepts(pixels, self.budget(budget))
    }

    /// Keeps a mask that was paid from [`GlyphStore::budget`].
    pub(crate) fn keep(&mut self, key: &GlyphKey, mask: GlyphMask, budget: &Budget) {
        let budget = if self.keeps { &self.account } else { budget };
        self.masks.add(key, mask, budget);
    }

    /// The name of an outline of the page for the key of a mask; `None` when its masks cannot be kept.
    pub(crate) fn name(&mut self, outline: u32, segments: &Segments<'_>) -> Option<u32> {
        if !self.keeps {
            return Some(outline);
        }
        let place = usize::try_from(outline).ok()?;
        let name = *self.page.get(place)?;
        if name != UNSEEN {
            return Some(name);
        }
        let name = self.find_or_add(segments)?;
        *self.page.get_mut(place)? = name;
        Some(name)
    }

    fn find_or_add(&mut self, segments: &Segments<'_>) -> Option<u32> {
        let (verbs, points) = (segments.verbs(), segments.points());
        let hash = verbs.iter().fold(0, |hash, &verb| mix(hash, verb as u64));
        let hash = points.iter().fold(hash, |hash, point| {
            let [x, y] = point.map(|value| u64::from(value.to_bits()));
            mix(hash, x | (y << 32))
        });
        let found = self.index.find(hash, |entry| {
            let Some(start) = self.known.get(entry) else {
                return false;
            };
            let end = self.known.get(entry.saturating_add(1));
            let verbs_end = end.map_or(self.verbs.len(), |end| end.verbs);
            let points_end = end.map_or(self.points.len(), |end| end.points);
            let known = self.points.get(start.points..points_end);
            self.verbs.get(start.verbs..verbs_end) == Some(verbs)
                && known.is_some_and(|known| {
                    known.len() == points.len()
                        && known.iter().zip(points).all(|(a, b)| is_same_point(a, b))
                })
        });
        if let Some(found) = found {
            return u32::try_from(found).ok();
        }
        let (start, account) = (
            Known {
                verbs: self.verbs.len(),
                points: self.points.len(),
            },
            &self.account,
        );
        let entry = self.known.len();
        let is_kept = verbs
            .iter()
            .all(|&verb| self.verbs.push(account, verb).is_ok())
            && points
                .iter()
                .all(|&point| self.points.push(account, point).is_ok())
            && self.known.reserve_one(account).is_ok()
            && self.index.add(hash, entry, account).is_ok()
            && self.known.push(account, start).is_ok();
        if !is_kept {
            self.verbs.truncate(start.verbs);
            self.points.truncate(start.points);
            return None;
        }
        u32::try_from(entry).ok()
    }

    /// Frees the memory.
    pub(crate) fn release(&mut self, budget: &Budget) {
        let budget = if self.keeps { &self.account } else { budget };
        self.masks.clear(budget);
        // Nothing but the masks is ever paid from the budget of the context.
        let account = &self.account;
        self.page.release(account);
        self.known.release(account);
        self.index.release(account);
        self.verbs.release(account);
        self.points.release(account);
    }
}
