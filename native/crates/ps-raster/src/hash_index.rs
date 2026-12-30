//! Finds the entries of a growing array by their hashes. An answer never depends on a hash alone: the caller compares the entry.

use crate::budget::{Budget, BudgetError};
use crate::buffer::Buffer;

/// The places of the smallest table.
const LEAST: usize = 64;

/// A free place.
const FREE: (u32, u32) = (0, u32::MAX);

/// Mixes a word into a hash.
#[must_use]
pub const fn mix(hash: u64, word: u64) -> u64 {
    // The constant is 2^64 divided by the golden ratio, which spreads neighbouring numbers.
    let mixed = (hash ^ word).wrapping_mul(0x9E37_79B9_7F4A_7C15);
    mixed ^ (mixed >> 32)
}

/// A table with open addressing, at most half full, of the low half of each hash and the number of its entry.
#[derive(Debug, Default)]
pub struct HashIndex {
    /// A power of two of places, or none.
    places: Buffer<(u32, u32)>,
    count: usize,
}

impl HashIndex {
    /// An empty index.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            places: Buffer::new(),
            count: 0,
        }
    }

    /// Walks the places of a hash from the first one on.
    fn walk(length: usize, hash: u64) -> impl Iterator<Item = usize> {
        let last = length.wrapping_sub(1);
        (0..length).map(move |step| (hash as usize).wrapping_add(step) & last)
    }

    /// The entry with a hash for which `is_same` holds.
    pub fn find(&self, hash: u64, mut is_same: impl FnMut(usize) -> bool) -> Option<usize> {
        for place in Self::walk(self.places.len(), hash) {
            let &(known, entry) = self.places.get(place)?;
            if entry == u32::MAX {
                return None;
            }
            let entry = usize::try_from(entry).ok()?;
            if known == hash as u32 && is_same(entry) {
                return Some(entry);
            }
        }
        None
    }

    /// Adds an entry that is not there.
    ///
    /// # Errors
    ///
    /// The refusal of the budget or the allocator, which leaves the index as it was.
    pub fn add(&mut self, hash: u64, entry: usize, budget: &Budget) -> Result<(), BudgetError> {
        let entry = u32::try_from(entry).ok().filter(|&entry| entry != u32::MAX);
        let entry = entry.ok_or(BudgetError::Overflow)?;
        if self.count.saturating_mul(2) >= self.places.len() {
            let length = self.places.len().saturating_mul(2).max(LEAST);
            let mut larger = Buffer::new();
            larger.fill(budget, length, FREE)?;
            for &(hash, entry) in self.places.iter().filter(|place| **place != FREE) {
                Self::put(&mut larger, u64::from(hash), entry);
            }
            core::mem::replace(&mut self.places, larger).release(budget);
        }
        Self::put(&mut self.places, hash, entry);
        self.count = self.count.saturating_add(1);
        Ok(())
    }

    fn put(places: &mut [(u32, u32)], hash: u64, entry: u32) {
        for place in Self::walk(places.len(), hash) {
            if let Some(place) = places.get_mut(place).filter(|place| **place == FREE) {
                *place = (hash as u32, entry);
                return;
            }
        }
    }

    /// Forgets the entries and keeps the memory.
    pub fn clear(&mut self) {
        self.places.iter_mut().for_each(|place| *place = FREE);
        self.count = 0;
    }

    /// Forgets the entries and frees the memory.
    pub fn release(&mut self, budget: &Budget) {
        self.places.release(budget);
        self.count = 0;
    }
}
